using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        const string ZoneMessage = "wz_zone_1";
        double zoneStart;
        float nextZoneTick;
        bool zoneLive, wasOutside;
        internal static bool StormActive => inst && InRoom && inst.zoneLive && !inst.roundEnding &&
            inst.wasOutside && inst.playerHp && !inst.playerHp.IsDead;
        internal static readonly Vector3 ZoneCenter = new Vector3(0f, 0f, -10f);

        internal static float RouteElapsed => inst != null && InRoom && inst.nm != null && inst.nm.IsListening
            ? (inst.zoneLive ? Mathf.Max(0f,(float)(inst.nm.ServerTime.Time-inst.zoneStart)) : inst.TrainingElapsed) : -1f;

        static float RadiusAt(float elapsed)
        {
            if (elapsed <= 120f) return 2050f;
            if (elapsed <= 225f) return Mathf.Lerp(2050f, 150f, (elapsed - 120f) / 105f);
            if (elapsed > 330f) return Mathf.Lerp(6f, .5f, (elapsed - 330f) / 15f);
            return Mathf.Lerp(150f, 6f, (elapsed - 225f) / 105f);
        }

        public static float ZoneRadius
        {
            get
            {
                if (inst == null || !InRoom || !inst.zoneLive || inst.roundEnding ||
                    inst.nm == null || !inst.nm.IsListening) return 0f;
                return RadiusAt((float)(inst.nm.ServerTime.Time - inst.zoneStart));
            }
        }

        internal static int ZoneSeconds => ZoneRadius > 0f ?
            Mathf.Max(0, Mathf.CeilToInt(345f - (float)(inst.nm.ServerTime.Time - inst.zoneStart))) : -1;
        internal static int Survivors
        {
            get
            {
                if (inst == null) return 0;
                int count = inst.playerHp != null && !inst.playerHp.IsDead ? 1 : 0;
                foreach (var peer in inst.puppets.Values)
                    if (peer.rp != null && peer.rp.Alive) count++;
                return count;
            }
        }

        bool entryPending;

        void EnterByParachute()
        {
            if (pc == null || !pc.isActiveAndEnabled || playerHp == null || playerHp.IsDead) return;
            entryPending = false;
            if (zoneLive) { DropIntoZone(); return; }
            if (roomWeapons != null) roomWeapons.SetAim(false);
            if(nm.IsServer)
            {
                trainingRouteKnown=true;
                RefreshCabinSlots();
            }
            if(TrainingElapsed>=0f && TrainingElapsed<PlayerController.RouteSeconds)
            { pc.BoardTransport(true); return; }
            if(!trainingRouteKnown) { entryPending=true; return; }
            // A late arrival after the common flight ended uses the existing
            // ground-entry location instead of spawning a second aircraft.
            var point=ZoneCenter+new Vector3((SeatFor(nm.LocalClientId)-1.5f)*12f,0f,0f);
            point.y=IslandTerrainStreamer.SampleHeight(point.x,point.z);
            pc.StartDrop(point);
        }

        void BeginZone()
        {
            if(InRoom && nm && nm.IsListening && nm.IsServer && handlersRegistered && roundEnding && coopMatchFinished &&
                nm.ConnectedClientsIds.Count>=2)
            {
                roundId++;roundEnding=false;
                BroadcastRound(1);DoRoundStart();
                if(panel)panel.SetActive(false);
                return;
            }
            if(InRoom && coopMode && !roundEnding)
            {
                SetStatus("طور البقاء يبدأ تلقائيا بعد هبوط الفريق ويتاح التجول في الجزيرة");
                return;
            }
            if (!InRoom || nm == null || !nm.IsListening || !nm.IsServer || roundEnding ||
                puppets.Count == 0 || !handlersRegistered)
            {
                SetStatus("يبدأ المضيف المنطقة بعد انضمام لاعب");
                return;
            }
            if (zoneLive) { SetStatus("المنطقة نشطة"); return; }
            ReconcileTeams();
            if (!TeamsCanStart) { SetStatus("تحتاج لاعبا واحدا على الأقل في كل فريق"); return; }

            if (pc == null || !pc.isActiveAndEnabled || playerHp == null || playerHp.IsDead || pc.Dropping)
            { SetStatus("عد إلى الأرض قبل البدء"); return; }
            foreach (var peer in puppets.Values)
                if (peer.airMode != 0 || peer.rp == null || peer.rp.Dropping || !peer.rp.Alive)
                { SetStatus("انتظر عودة اللاعبين إلى الأرض"); return; }
            roundId++;
            BroadcastRound(1);
            DoRoundStart();
            if (roomWeapons != null) roomWeapons.SetLootMode(true);
            zoneLive = true;
            zoneStart = nm.ServerTime.Time;
            DropIntoZone();
            nextZoneTick = Time.unscaledTime + 1f;
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) SendZone(id, true);
            panel.SetActive(false);
            Toast("بدأت المنطقة الآمنة حول ساحة البداية");
        }

        void DropIntoZone()
        {
            if (pc == null || !pc.isActiveAndEnabled || playerHp == null || playerHp.IsDead) return;
            if (RouteElapsed >= 0f && RouteElapsed < PlayerController.RouteSeconds)
            {
                pc.BoardTransport(true);
                return;
            }
            float angle = (nm.LocalClientId % 4) * Mathf.PI * .5f + .7853982f;
            float span = Mathf.Min(167f, ZoneRadius * .55f);
            var point = ZoneCenter + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * span;
            point.y = IslandTerrainStreamer.SampleHeight(point.x, point.z);
            pc.StartDrop(point);
        }

        internal static bool RouteHost => InRoom && inst && inst.nm && inst.nm.IsServer && !inst.roundEnding;

        internal static void PublishAircraft()
        {
            if (!RouteHost) return;
            if(!inst.zoneLive) { inst.PublishCabinSnapshot(false); return; }
            foreach (var id in inst.nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) inst.SendZone(id);
        }

        void SendZone(ulong id, bool deploy = false)
        {
            if (!zoneLive || roundEnding) return;
            using (var writer = new FastBufferWriter(16, Allocator.Temp))
            {
                writer.WriteValueSafe(roundId);
                writer.WriteValueSafe(zoneStart);
                writer.WriteValueSafe(deploy);
                writer.WriteValueSafe(pc ? pc.AircraftIndex : (byte)0);
                nm.CustomMessagingManager.SendNamedMessage(ZoneMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        void ReceiveZone(ulong sender, FastBufferReader reader)
        {
            if (!InRoom || sender != NetworkManager.ServerClientId || nm == null || nm.IsServer) return;
            reader.ReadValueSafe(out uint epoch);
            reader.ReadValueSafe(out double start);
            reader.ReadValueSafe(out bool deploy);
            if (epoch != roundId || roundEnding) return;
            if (reader.TryBeginRead(1))
            {
                reader.ReadValueSafe(out byte aircraft);
                if (pc && aircraft < 3 && (deploy || !zoneLive || pc.AircraftIndex != aircraft))
                    pc.SelectAircraft(aircraft);
            }
            if (zoneLive && zoneStart == start) return;
            if (roomWeapons != null) roomWeapons.SetLootMode(true);
            zoneStart = start;
            zoneLive = true;
            awaitingZoneEntry=false;
            if (deploy) { entryPending = false; DropIntoZone(); }
            else if (entryPending) EnterByParachute();
            Toast("المنطقة الآمنة نشطة، راجع الخريطة");
        }

        static bool Outside(Vector3 pos, float radius)
        {
            var delta = pos - ZoneCenter;
            return delta.x * delta.x + delta.z * delta.z > radius * radius;
        }

        void TickZone()
        {
            if (!zoneLive || roundEnding || pc == null || Time.unscaledTime < nextZoneTick) return;
            nextZoneTick = Time.unscaledTime + 1f;
            float radius = ZoneRadius;
            if (radius <= 0f) return;
            var jet = JetFlight.Instance;
            Vector3 pos = jet != null && jet.Piloted ? jet.transform.position : pc.transform.position;
            bool outside = Outside(pos, radius);
            if (outside && !wasOutside)
            {
                Sfx.Play2D("alert",.58f);
                Toast("خارج المنطقة الآمنة، عد إلى الدائرة");
            }
            else if (!outside && wasOutside) Sfx.Play2D("open",.32f);
            wasOutside = outside;
            if (!nm.IsServer) return;
            float damage = radius > 150f ? 3f : radius > 35f ? 6f : 12f;
            if (outside && playerHp != null && !playerHp.IsDead) playerHp.Damage(damage);
            foreach (var item in puppets)
            {
                var p = item.Value;
                if (p.rp == null || !p.rp.Alive || Time.unscaledTime - p.last > 1f) continue;
                var at = p.airMode == 1 || p.airMode == 2 ? p.lastGround : p.pos;
                if (Outside(at, radius)) SendHit(item.Key, damage);
            }
        }
    }
}
