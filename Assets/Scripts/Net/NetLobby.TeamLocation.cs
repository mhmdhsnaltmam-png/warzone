using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        // Explicit opt-in sharing of virtual player locations, only within the
        // current teammate group. No device location or external service.
        const string TeamLocationRequest="wz_friend_location_request_1";
        const string TeamLocationNotice="wz_friend_location_notice_1";
        const string TeamMapNoteRequest="wz_team_map_note_request_1";
        const string TeamMapNoteNotice="wz_team_map_note_notice_1";
        // Map annotations are UI-local fractions only, not scene coordinates.
        readonly Dictionary<ulong,float> lastNoteRequest=new Dictionary<ulong,float>();
        Vector2 noteFraction;
        ulong noteAuthor=ulong.MaxValue;
        float nextShareNote;
        readonly Dictionary<ulong,float> lastLocationRequest=new Dictionary<ulong,float>();
        ulong followedTeammate=ulong.MaxValue;
        Vector3 followedPoint;
        float nextShareLocation;

        bool LocationRoom => InRoom && nm && nm.IsListening && handlersRegistered &&
            teamsReady && teamMode && !roundEnding;

        internal static bool CanShareGameLocation
        {
            get
            {
                var me=inst;
                if(!me || !me.LocationRoom || !me.pc || !me.playerHp || me.playerHp.IsDead) return false;
                foreach(var pair in me.teams)
                    if(me.SameTeam(me.nm.LocalClientId,pair.Key)) return true;
                return false;
            }
        }

        void RegisterTeamLocation()
        {
            if(nm.IsServer)
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(TeamLocationRequest,ReceiveLocationRequest);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(TeamMapNoteRequest,ReceiveMapNoteRequest);
            }
            else
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(TeamLocationNotice,ReceiveLocationNotice);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(TeamMapNoteNotice,ReceiveMapNoteNotice);
            }
        }

        void UnregisterTeamLocation()
        {
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(nm.IsServer?TeamLocationRequest:TeamLocationNotice);
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(nm.IsServer?TeamMapNoteRequest:TeamMapNoteNotice);
        }

        void ResetTeamLocation()
        {
            followedTeammate=ulong.MaxValue;
            followedPoint=Vector3.zero;
            nextShareLocation=0f;
            lastLocationRequest.Clear();
            lastNoteRequest.Clear();
            noteAuthor=ulong.MaxValue; nextShareNote=0f;
        }

        internal static void ShareGameLocation()
        {
            var me=inst;
            if(!CanShareGameLocation)
            {
                Toast("مشاركة الموقع متاحة مع زميل الفريق");
                return;
            }
            if(Time.unscaledTime<me.nextShareLocation) return;
            me.nextShareLocation=Time.unscaledTime+1f;
            if(me.nm.IsServer) me.HostShareLocation(me.nm.LocalClientId);
            else
            {
                using(var w=new FastBufferWriter(8,Allocator.Temp))
                {
                    w.WriteValueSafe(me.roundId);
                    me.nm.CustomMessagingManager.SendNamedMessage(TeamLocationRequest,NetworkManager.ServerClientId,
                        w,NetworkDelivery.ReliableSequenced);
                }
                Toast("جاري إرسال موقعك لزميلك",1.5f);
            }
        }

        bool TryGameAvatarPoint(ulong owner,out Vector3 point)
        {
            point=default;
            if(owner==nm.LocalClientId)
            {
                if(!pc || !playerHp || playerHp.IsDead) return false;
                point=pc.transform.position;
                // A passenger uses the displayed game seat. For a local
                // vehicle occupant, the existing avatar pose is its scene origin.
                if(localRideActive) { FollowLocalPassengerSeat(); point=pc.transform.position; }
                else if(!localWatching)
                {
                    GetAirState(out byte mode,out Vector3 avatarPoint,out _);
                    if(mode==3 || mode>=4) point=avatarPoint;
                }
            }
            else
            {
                if(!puppets.TryGetValue(owner,out var peer) || !peer.rp || !peer.rp.Alive ||
                    peer.epoch!=roundId || Time.unscaledTime-peer.last>1.5f) return false;
                // The existing authoritative avatar position already represents
                // the character rather than the camera of a virtual observer.
                point=peer.pos;
            }
            return point.sqrMagnitude<16000000f;
        }

        void HostShareLocation(ulong owner)
        {
            if(!LocationRoom || !nm.IsServer || !nm.ConnectedClients.ContainsKey(owner) ||
                !TryGameAvatarPoint(owner,out var point)) return;
            float now=Time.unscaledTime;
            if(lastLocationRequest.TryGetValue(owner,out float previous) && now-previous<.85f) return;
            lastLocationRequest[owner]=now;
            bool teammateFound=false;
            foreach(ulong id in nm.ConnectedClientsIds)
                if(SameTeam(owner,id)) { teammateFound=true; break; }
            if(!teammateFound) return;
            foreach(ulong id in nm.ConnectedClientsIds)
            {
                if(id!=owner && !SameTeam(owner,id)) continue;
                if(id==nm.LocalClientId) ApplyLocationNotice(owner,point);
                else
                {
                    using(var w=new FastBufferWriter(32,Allocator.Temp))
                    {
                        w.WriteValueSafe(roundId);
                        w.WriteValueSafe(owner);
                        w.WriteValueSafe(point);
                        nm.CustomMessagingManager.SendNamedMessage(TeamLocationNotice,id,w,NetworkDelivery.ReliableSequenced);
                    }
                }
            }
        }

        void ReceiveLocationRequest(ulong sender,FastBufferReader r)
        {
            if(!LocationRoom || !nm.IsServer || r.Length-r.Position!=4 || !r.TryBeginRead(4)) return;
            r.ReadValueSafe(out uint epoch);
            if(epoch==roundId) HostShareLocation(sender);
        }

        void ReceiveLocationNotice(ulong sender,FastBufferReader r)
        {
            if(!LocationRoom || nm.IsServer || sender!=NetworkManager.ServerClientId ||
                r.Length-r.Position!=24 || !r.TryBeginRead(24)) return;
            r.ReadValueSafe(out uint epoch);
            r.ReadValueSafe(out ulong owner);
            r.ReadValueSafe(out Vector3 point);
            if(epoch!=roundId || !(point.sqrMagnitude<16000000f)) return;
            ApplyLocationNotice(owner,point);
        }

        void ApplyLocationNotice(ulong owner,Vector3 point)
        {
            if(owner==nm.LocalClientId)
            {
                Toast("تم إرسال موقعك لزميلك",2f);
                return;
            }
            if(!SameTeam(owner,nm.LocalClientId)) return;
            followedTeammate=owner;
            followedPoint=point;
            Toast("وصل موقع زميلك — اتبع العلامة الذهبية",3f);
        }

        static bool ValidMapNote(Vector2 fraction) =>
            fraction.x>=0f && fraction.x<=1f && fraction.y>=0f && fraction.y<=1f;

        internal static void ShareMapNote(Vector2 fraction)
        {
            var me=inst;
            if(!CanShareGameLocation || !ValidMapNote(fraction) || Time.unscaledTime<me.nextShareNote) return;
            me.nextShareNote=Time.unscaledTime+1f;
            if(me.nm.IsServer) me.HostMapNote(me.nm.LocalClientId,fraction);
            else
            {
                using(var w=new FastBufferWriter(16,Allocator.Temp))
                {
                    w.WriteValueSafe(me.roundId);
                    w.WriteValueSafe(fraction);
                    me.nm.CustomMessagingManager.SendNamedMessage(TeamMapNoteRequest,NetworkManager.ServerClientId,
                        w,NetworkDelivery.ReliableSequenced);
                }
            }
        }

        void HostMapNote(ulong author,Vector2 fraction)
        {
            if(!LocationRoom || !nm.IsServer || !nm.ConnectedClients.ContainsKey(author) ||
                !ValidMapNote(fraction)) return;
            float now=Time.unscaledTime;
            if(lastNoteRequest.TryGetValue(author,out float last) && now-last<.85f) return;
            lastNoteRequest[author]=now;
            foreach(ulong id in nm.ConnectedClientsIds)
            {
                if(id!=author && !SameTeam(author,id)) continue;
                if(id==nm.LocalClientId) ApplyMapNote(author,fraction);
                else
                {
                    using(var w=new FastBufferWriter(24,Allocator.Temp))
                    {
                        w.WriteValueSafe(roundId);
                        w.WriteValueSafe(author);
                        w.WriteValueSafe(fraction);
                        nm.CustomMessagingManager.SendNamedMessage(TeamMapNoteNotice,id,w,NetworkDelivery.ReliableSequenced);
                    }
                }
            }
        }

        void ReceiveMapNoteRequest(ulong sender,FastBufferReader r)
        {
            if(!LocationRoom || !nm.IsServer || r.Length-r.Position!=12 || !r.TryBeginRead(12)) return;
            r.ReadValueSafe(out uint epoch);
            r.ReadValueSafe(out Vector2 fraction);
            if(epoch==roundId) HostMapNote(sender,fraction);
        }

        void ReceiveMapNoteNotice(ulong sender,FastBufferReader r)
        {
            if(!LocationRoom || nm.IsServer || sender!=NetworkManager.ServerClientId ||
                r.Length-r.Position!=20 || !r.TryBeginRead(20)) return;
            r.ReadValueSafe(out uint epoch);
            r.ReadValueSafe(out ulong author);
            r.ReadValueSafe(out Vector2 fraction);
            if(epoch==roundId) ApplyMapNote(author,fraction);
        }

        void ApplyMapNote(ulong author,Vector2 fraction)
        {
            if(!ValidMapNote(fraction) || (author!=nm.LocalClientId && !SameTeam(author,nm.LocalClientId))) return;
            noteAuthor=author;
            noteFraction=fraction;
            Toast(author==nm.LocalClientId?"تم إرسال علامة الخريطة":"وصلت علامة من زميلك على خريطة الجزيرة",2.5f);
        }

        // Only the ordinary map UI consumes these display fractions.
        internal static bool TryMapNote(out Vector2 fraction)
        {
            fraction=default;
            var me=inst;
            if(!me || !me.LocationRoom || me.noteAuthor==ulong.MaxValue ||
                (me.noteAuthor!=me.nm.LocalClientId && !me.SameTeam(me.noteAuthor,me.nm.LocalClientId))) return false;
            fraction=me.noteFraction;
            return true;
        }

        internal static void ClearMapNote() { if(inst) inst.noteAuthor=ulong.MaxValue; }

        internal static void CancelGameLocation()
        {
            if(inst) inst.followedTeammate=ulong.MaxValue;
        }

        internal static bool TryFollowedGameLocation(out Vector3 point,out bool fresh)
        {
            point=default; fresh=false;
            var me=inst;
            if(!me || !me.LocationRoom || me.followedTeammate==ulong.MaxValue) return false;
            ulong owner=me.followedTeammate;
            if(!me.SameTeam(owner,me.nm.LocalClientId) ||
                (me.puppets.TryGetValue(owner,out var peer) && peer.rp && !peer.rp.Alive))
            {
                me.followedTeammate=ulong.MaxValue;
                return false;
            }
            fresh=me.TryGameAvatarPoint(owner,out var latest);
            if(fresh) me.followedPoint=latest;
            point=me.followedPoint;
            return true;
        }
    }
}
