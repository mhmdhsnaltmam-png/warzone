using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        const string CarMessage = "wz_car_1";
        const ulong EmptySeat = ulong.MaxValue;
        const byte Board = 0, Park = 1, Snapshot = 2;
        readonly ulong[] drivers = { EmptySeat, EmptySeat, EmptySeat, EmptySeat, EmptySeat, EmptySeat, EmptySeat };
        readonly float[] carTimes = new float[TrainingCar.VehicleCount];
        readonly Vector3[] positions = new Vector3[TrainingCar.VehicleCount];
        readonly float[] headings = new float[TrainingCar.VehicleCount];
        float nextBoard;
        int pendingCar = -1;

        internal static bool SeatFree(int index) => !InRoom ||
            (inst != null && index >= 0 && index < inst.drivers.Length && inst.drivers[index] == EmptySeat);

        void ResetCars()
        {
            for (byte i = 0; i < drivers.Length; i++)
            {
                drivers[i] = EmptySeat;
                var car = TrainingCar.At(i);
                if (car == null) continue;
                car.ResetCar();
                positions[i] = car.transform.position;
                headings[i] = car.transform.eulerAngles.y;
            }
            nextBoard = 0f;
            pendingCar = -1;
        }

        internal static void RequestCar(byte index)
        {
            var me = inst;
            if (me == null || !InRoom || !me.handlersRegistered || me.nm == null ||
                !me.nm.IsListening || me.roundEnding || index >= me.drivers.Length || Time.unscaledTime < me.nextBoard) return;
            me.nextBoard = Time.unscaledTime + .6f;
            if (me.nm.IsServer) me.Claim(index, me.nm.LocalClientId);
            else if (me.cratesSynced)
            {
                me.pendingCar = index;
                me.SendCar(NetworkManager.ServerClientId, Board, index);
            }
            else Toast("انتظر مزامنة الغرفة");
        }

        internal static void ParkCar(TrainingCar car)
        {
            var me = inst;
            if (!InRoom || me == null || me.nm == null || !me.nm.IsListening || !me.handlersRegistered) return;
            byte i = car.Index;
            if (i >= me.drivers.Length || me.drivers[i] != me.nm.LocalClientId) return;
            me.positions[i] = car.transform.position;
            me.headings[i] = car.transform.eulerAngles.y;
            if (me.nm.IsServer) me.Release(i);
            else me.SendCar(NetworkManager.ServerClientId, Park, i);
        }

        void SendCar(ulong to, byte action, byte index)
        {
            using (var w = new FastBufferWriter(40, Allocator.Temp))
            {
                w.WriteValueSafe(action); w.WriteValueSafe(index); w.WriteValueSafe(roundId);
                w.WriteValueSafe(drivers[index]); w.WriteValueSafe(positions[index]); w.WriteValueSafe(headings[index]);
                nm.CustomMessagingManager.SendNamedMessage(CarMessage, to, w, NetworkDelivery.ReliableSequenced);
            }
        }

        void PublishCar(byte i)
        {
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) SendCar(id, Snapshot, i);
        }

        void Claim(byte i, ulong id)
        {
            var car = TrainingCar.At(i);
            if (car == null) return;
            float range = car.Reach;
            bool near = id == nm.LocalClientId
                ? pc != null && pc.isActiveAndEnabled && pc.GroundedNow && !pc.Dropping &&
                    playerHp != null && !playerHp.IsDead && (pc.transform.position - positions[i]).sqrMagnitude <= range * range
                : puppets.TryGetValue(id, out var peer) && peer.rp != null && peer.rp.Alive &&
                    peer.airMode == 0 && !peer.rp.Dropping && Time.unscaledTime - peer.last < .65f &&
                    (peer.pos - positions[i]).sqrMagnitude <= (range + 1f) * (range + 1f);
            if (roundEnding || car == null || !near || IsRidePassenger(id) || IsRescueDowned(id) || drivers[i] != EmptySeat ||
                System.Array.IndexOf(drivers, id) >= 0 || NetWorldSync.HasSeat(id))
            {
                if (id == nm.LocalClientId) Toast("المركبة غير متاحة");
                else SendCar(id, Snapshot, i);
                return;
            }
            if (id == nm.LocalClientId && !TakeWheel(car)) return;
            drivers[i] = id;
            carTimes[i] = Time.unscaledTime;
            PublishCar(i);
        }

        bool TakeWheel(TrainingCar car)
        {
            if (roundEnding || pc == null || playerHp == null || playerHp.IsDead ||
                GameUI.Instance == null || (pc.transform.position - car.transform.position).sqrMagnitude > (car.Reach + 1f) * (car.Reach + 1f)) return false;
            GameUI.Instance.DriveCar(car);
            return TrainingCar.Instance == car;
        }

        void Release(byte i)
        {
            drivers[i] = EmptySeat;
            var car = TrainingCar.At(i);
            if (car != null) car.Place(positions[i], headings[i]);
            PublishCar(i);
        }

        bool AcceptDrive(byte mode, ulong id, Vector3 position, float yaw)
        {
            if (mode < 4) return true;
            int i = mode - 4;
            if (i >= drivers.Length || drivers[i] != id) return false;
            var car = TrainingCar.At(i);
            if (car == null || (car.Boat && !RiverLaunch.Afloat(position))) return false;
            float dt = Mathf.Clamp(Time.unscaledTime - carTimes[i], 0f, 2f);
            float bound = 2f + 18f * dt;
            if ((positions[i] - position).sqrMagnitude > bound * bound ||
                Mathf.Abs(Mathf.DeltaAngle(headings[i], yaw)) > 15f + 100f * dt) return false;
            positions[i] = position;
            headings[i] = yaw;
            carTimes[i] = Time.unscaledTime;
            return true;
        }

        void ReceiveCar(ulong sender, FastBufferReader r)
        {
            if (!InRoom || nm == null || !r.TryBeginRead(30)) return;
            r.ReadValueSafe(out byte action); r.ReadValueSafe(out byte i); r.ReadValueSafe(out uint epoch);
            r.ReadValueSafe(out ulong owner); r.ReadValueSafe(out Vector3 pos); r.ReadValueSafe(out float yaw);
            if (epoch != roundId || i >= drivers.Length) return;
            var car = TrainingCar.At(i);
            if (car == null) return;
            if (nm.IsServer)
            {
                if (action == Board) Claim(i, sender);
                else if (action == Park && drivers[i] == sender)
                {
                    if (pos.sqrMagnitude < 16000000f && Mathf.Abs(yaw) < 1000000f)
                        AcceptDrive((byte)(4+i), sender, pos, yaw);
                    Release(i);
                }
                return;
            }
            if (sender != NetworkManager.ServerClientId || action != Snapshot) return;
            bool requested = pendingCar == i;
            if (requested)
            {
                pendingCar = -1;
                if (owner != nm.LocalClientId) Toast("المركبة غير متاحة");
            }
            drivers[i] = owner;
            positions[i] = pos;
            headings[i] = yaw;
            if (owner == nm.LocalClientId && TrainingCar.Instance == car) return;
            if (TrainingCar.Instance == car) car.Leave(true, false);
            car.Place(pos, yaw);
            if (owner == nm.LocalClientId && (!requested || !TakeWheel(car))) SendCar(NetworkManager.ServerClientId, Park, i);
        }

        void CheckCars()
        {
            if (!InRoom) return;
            if (nm == null || !nm.IsListening)
            {
                if (TrainingCar.Instance != null) TrainingCar.Instance.Leave(true, false);
                return;
            }
            if (!nm.IsServer || !handlersRegistered) return;
            for (byte i = 0; i < drivers.Length; i++)
            {
                ulong id = drivers[i];
                if (id == EmptySeat) continue;
                if (id == nm.LocalClientId)
                {
                    var car = TrainingCar.At(i);
                    if (car != null && TrainingCar.Instance == car)
                    {
                        positions[i] = car.transform.position;
                        headings[i] = car.transform.eulerAngles.y;
                    }
                    else Release(i);
                }
                else if (!nm.ConnectedClients.ContainsKey(id) || Time.unscaledTime - carTimes[i] > 3f) Release(i);
            }
        }
    }
}
