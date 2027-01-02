using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        const string CabinMessage="wz_cabin_v1";
        readonly Dictionary<ulong,byte> cabinSlots=new Dictionary<ulong,byte>(NetConfig.MaxPlayers);
        readonly List<ulong> departedSlots=new List<ulong>(NetConfig.MaxPlayers);
        double trainingRouteStart=double.NaN;
        bool trainingRouteKnown, awaitingZoneEntry;
        float nextCabinRosterCheck, nextRosterRefresh;
        readonly HashSet<ulong> confirmedDepartures = new HashSet<ulong>();

        internal static int LocalCabinSlot => inst && inst.nm && inst.cabinSlots.TryGetValue(inst.nm.LocalClientId,out byte slot) ? slot : 0;
        internal static bool CabinWaitingForPeers => inst && InRoom && !inst.zoneLive && inst.trainingRouteKnown && double.IsNaN(inst.trainingRouteStart);
        int SeatFor(ulong id) => cabinSlots.TryGetValue(id,out byte slot) ? slot : (int)(id % (ulong)NetConfig.MaxPlayers);

        float TrainingElapsed
        {
            get
            {
                if(!trainingRouteKnown) return -1f;
                return double.IsNaN(trainingRouteStart) ? 0f : Mathf.Max(0f,(float)(nm.ServerTime.Time-trainingRouteStart));
            }
        }
        void ResetCabinClock(bool resetSeats)
        {
            trainingRouteStart=double.NaN;
            awaitingZoneEntry=false;
            trainingRouteKnown=nm && nm.IsServer;
            if(resetSeats) { cabinSlots.Clear(); confirmedDepartures.Clear(); }
        }

        // The server assigns each connected player one stable seat. A departed
        // client's seat can be reused, but existing passengers never change seats.
        void RefreshCabinSlots()
        {
            if(!nm || !nm.IsServer) return;
            CabinLayout.Assign(cabinSlots,nm.ConnectedClientsIds,departedSlots);
        }

        void PublishCabinSnapshot(bool startIfReady)
        {
            if(!nm || !nm.IsServer || !InRoom || !handlersRegistered) return;
            RefreshCabinSlots();
            trainingRouteKnown=true;
            // The first player waits in the aircraft until another client
            // finishes room entry. Everyone then uses the same server clock.
            if(startIfReady && !zoneLive && cabinSlots.Count>=2 && double.IsNaN(trainingRouteStart))
                trainingRouteStart=nm.ServerTime.Time;
            foreach(ulong id in nm.ConnectedClientsIds)
            {
                if(id==nm.LocalClientId) continue;
                using(var w=new FastBufferWriter(64,Allocator.Temp))
                {
                    w.WriteValueSafe(roundId);
                    w.WriteValueSafe(trainingRouteStart);
                    w.WriteValueSafe(pc ? pc.AircraftIndex : (byte)0);
                    w.WriteValueSafe((byte)cabinSlots.Count);
                    foreach(var pair in cabinSlots) { w.WriteValueSafe(pair.Key); w.WriteValueSafe(pair.Value); }
                    w.WriteValueSafe(NextVisualOrder());
                    nm.CustomMessagingManager.SendNamedMessage(CabinMessage,id,w,NetworkDelivery.ReliableSequenced);
                }
            }
        }

        void ReceiveCabin(ulong sender,FastBufferReader reader)
        {
            if(!InRoom || !nm || nm.IsServer || sender!=NetworkManager.ServerClientId || !reader.TryBeginRead(14)) return;
            reader.ReadValueSafe(out uint epoch);
            reader.ReadValueSafe(out double start);
            reader.ReadValueSafe(out byte aircraft);
            reader.ReadValueSafe(out byte count);
            if(epoch!=roundId || roundEnding || aircraft>=3 || count>NetConfig.MaxPlayers ||
                double.IsInfinity(start) || !reader.TryBeginRead(count*9)) return;
            var next=new Dictionary<ulong,byte>(NetConfig.MaxPlayers);
            int used=0;
            for(int i=0;i<count;i++)
            {
                reader.ReadValueSafe(out ulong id);
                reader.ReadValueSafe(out byte slot);
                if(slot>=NetConfig.MaxPlayers || next.ContainsKey(id) || (used&(1<<slot))!=0) return;
                next[id]=slot; used|=1<<slot;
            }
            if(!next.ContainsKey(nm.LocalClientId) || !AcceptRoster(reader,ref cabinOrder)) return;
            // A delayed movement packet must not resurrect a disconnected peer.
            foreach (var id in cabinSlots.Keys)
                if (!next.ContainsKey(id) && !PreserveNewerMotion(id)) confirmedDepartures.Add(id);
            foreach (var id in next.Keys) confirmedDepartures.Remove(id);
            departedSlots.Clear();
            foreach (var entry in puppets)
                if (!next.ContainsKey(entry.Key) && !PreserveNewerMotion(entry.Key) && Time.unscaledTime-entry.Value.last>StaleStateSeconds)
                    departedSlots.Add(entry.Key);
            foreach (var id in departedSlots) confirmedDepartures.Add(id);
            foreach (var id in confirmedDepartures)
                if (puppets.TryGetValue(id,out var gone))
                {
                    if (gone.t) { gone.t.gameObject.SetActive(false); Destroy(gone.t.gameObject); }
                    puppets.Remove(id);
                }
            cabinSlots.Clear();
            foreach(var pair in next) cabinSlots.Add(pair.Key,pair.Value);
            trainingRouteKnown=true;
            trainingRouteStart=start;
            if(pc && !zoneLive)
            {
                if(pc.AircraftIndex!=aircraft) pc.SelectAircraft(aircraft);
                if(entryPending && cratesSynced && !awaitingZoneEntry) EnterByParachute();
            }
        }

        void TickCabinRoster()
        {
            if(!InRoom || !nm || !nm.IsServer || !handlersRegistered || Time.unscaledTime<nextCabinRosterCheck) return;
            nextCabinRosterCheck=Time.unscaledTime+1f;
            bool changed=cabinSlots.Count!=nm.ConnectedClientsIds.Count;
            if(!changed) foreach(ulong id in nm.ConnectedClientsIds)
                if(!cabinSlots.ContainsKey(id)) { changed=true; break; }
            if(changed || Time.unscaledTime>=nextRosterRefresh)
            {
                nextRosterRefresh=Time.unscaledTime+8f;
                PublishCabinSnapshot(false);
            }
        }

        // Share a single exterior aircraft while any passengers remain aboard.
        void LateUpdate()
        {
            if(!InRoom) return;
            // Capture inventory after gameplay Update, including late equipment changes.
            TickBag();
            ulong exteriorOwner=ulong.MaxValue;
            foreach(var kv in puppets)
                if(kv.Value.epoch==roundId && kv.Value.rp && kv.Value.rp.Boarded && kv.Value.rp.Alive && kv.Key<exteriorOwner)
                    exteriorOwner=kv.Key;
            foreach(var kv in puppets)
            {
                var pp=kv.Value;
                if(!pp.rp || !pp.t) continue;
                if(pp.epoch!=roundId || !pp.rp.Boarded || !pp.rp.Alive) { pp.cabin?.Hide(); continue; }
                if(pc && !pc.OnTransport && !pc.TransportVisible && kv.Key==exteriorOwner && pp.aircraft!=0)
                {
                    if(pp.cabin==null) pp.cabin=new DropAircraft();
                    if(pp.cabin.Select((byte)(pp.aircraft-1),pp.t)) pp.cabin.Place(pp.pos);
                }
                else pp.cabin?.Hide();
            }
            FollowLocalPassengerSeat();
            RenderPassengerSeats();
            LatePassengerCarCamera();
            LatePassengerFlightView();
            SampleObserverView();
        }
    }
}
