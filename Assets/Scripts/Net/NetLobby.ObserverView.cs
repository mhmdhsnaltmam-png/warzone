using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        // Rendered virtual-game camera presentation only. No input, control,
        // aim/target state, gameplay transforms or simulation are exchanged here.
        const string ViewToHost="wz_viewonly_stage_1";
        const string ViewToPeer="wz_viewonly_stage_2";
        const int ViewBytes=41;

        struct ObserverFrame
        {
            internal uint sequence;
            internal byte mode;
            internal Vector3 offset;
            internal Quaternion rotation;
            internal float fov, received;
        }

        readonly Dictionary<ulong,ObserverFrame> observerFrames=new Dictionary<ulong,ObserverFrame>();
        uint observerSequence;
        float nextObserverSample;
        ulong displayedViewOwner=ulong.MaxValue;
        Transform displayedViewAnchor;
        byte displayedViewMode;
        Vector3 displayedOffset;
        Quaternion displayedRotation;
        float displayedFov;

        void RegisterObserverViews()
        {
            if(nm.IsServer) nm.CustomMessagingManager.RegisterNamedMessageHandler(ViewToHost,ReceiveViewAtHost);
            else nm.CustomMessagingManager.RegisterNamedMessageHandler(ViewToPeer,ReceiveViewAtPeer);
        }

        void UnregisterObserverViews()
        {
            nm.CustomMessagingManager.UnregisterNamedMessageHandler(nm.IsServer?ViewToHost:ViewToPeer);
        }

        void ResetObserverPresentation()
        {
            displayedViewOwner=ulong.MaxValue;
            displayedViewAnchor=null;
            displayedViewMode=0;
        }

        void ResetObserverViews()
        {
            observerFrames.Clear();
            observerSequence=0;
            nextObserverSample=0f;
            ResetObserverPresentation();
        }

        bool ObserverRoom => InRoom && nm && nm.IsListening && handlersRegistered && teamsReady && teamMode && !roundEnding;

        static bool ObserverCarMode(byte mode) =>
            mode>=4 && mode<4+TrainingCar.VehicleCount && !TrainingCar.IsBoatSlot(mode-4);

        static bool ObserverMode(byte mode) => mode==2 || mode==3 || ObserverCarMode(mode);

        static bool ValidObserverView(ObserverFrame f) =>
            ObserverMode(f.mode) && f.sequence!=0 && f.offset.sqrMagnitude<=14400f &&
            f.fov>=5f && f.fov<=120f &&
            (f.rotation.x*f.rotation.x+f.rotation.y*f.rotation.y+
             f.rotation.z*f.rotation.z+f.rotation.w*f.rotation.w)>.95f &&
            (f.rotation.x*f.rotation.x+f.rotation.y*f.rotation.y+
             f.rotation.z*f.rotation.z+f.rotation.w*f.rotation.w)<1.05f;

        void WriteObserverFrame(FastBufferWriter w,ObserverFrame f)
        {
            w.WriteValueSafe(roundId);
            w.WriteValueSafe(f.sequence);
            w.WriteValueSafe(f.mode);
            w.WriteValueSafe(f.offset);
            w.WriteValueSafe(new Vector4(f.rotation.x,f.rotation.y,f.rotation.z,f.rotation.w));
            w.WriteValueSafe(f.fov);
        }

        bool ReadObserverFrame(FastBufferReader r,out ObserverFrame frame)
        {
            frame=default;
            if(r.Length-r.Position!=ViewBytes || !r.TryBeginRead(ViewBytes)) return false;
            r.ReadValueSafe(out uint epoch);
            r.ReadValueSafe(out uint sequence);
            r.ReadValueSafe(out byte mode);
            r.ReadValueSafe(out Vector3 offset);
            r.ReadValueSafe(out Vector4 rotation);
            r.ReadValueSafe(out float fov);
            if(epoch!=roundId) return false;
            frame=new ObserverFrame {sequence=sequence,mode=mode,offset=offset,
                rotation=new Quaternion(rotation.x,rotation.y,rotation.z,rotation.w),fov=fov,
                received=Time.unscaledTime};
            return ValidObserverView(frame);
        }

        bool PeerViewEligible(ulong owner,byte mode) =>
            puppets.TryGetValue(owner,out var peer) && peer.rp && peer.rp.Alive && peer.epoch==roundId &&
            peer.airMode==mode && (!ObserverCarMode(mode) || drivers[mode-4]==owner);

        bool StoreObserverView(ulong owner,ObserverFrame frame)
        {
            if(observerFrames.TryGetValue(owner,out var old) &&
                !RemotePresentation.Newer(frame.sequence,old.sequence)) return false;
            frame.received=Time.unscaledTime;
            observerFrames[owner]=frame;
            return true;
        }

        void RelayObserverView(ulong owner,ObserverFrame frame)
        {
            foreach(ulong id in nm.ConnectedClientsIds)
            {
                if(id==nm.LocalClientId || id==owner || !SameTeam(owner,id)) continue;
                using(var w=new FastBufferWriter(64,Allocator.Temp))
                {
                    w.WriteValueSafe(owner);
                    WriteObserverFrame(w,frame);
                    nm.CustomMessagingManager.SendNamedMessage(ViewToPeer,id,w,NetworkDelivery.UnreliableSequenced);
                }
            }
        }

        void ReceiveViewAtHost(ulong sender,FastBufferReader r)
        {
            if(!ObserverRoom || !nm.IsServer || !nm.ConnectedClients.ContainsKey(sender) ||
                !ReadObserverFrame(r,out var frame) || !PeerViewEligible(sender,frame.mode)) return;
            if(!StoreObserverView(sender,frame)) return;
            RelayObserverView(sender,frame);
        }

        void ReceiveViewAtPeer(ulong sender,FastBufferReader r)
        {
            if(!ObserverRoom || nm.IsServer || sender!=NetworkManager.ServerClientId || !r.TryBeginRead(8)) return;
            r.ReadValueSafe(out ulong owner);
            if(!SameTeam(owner,nm.LocalClientId) || !ReadObserverFrame(r,out var frame) ||
                !PeerViewEligible(owner,frame.mode)) return;
            StoreObserverView(owner,frame);
        }

        void SampleObserverView()
        {
            if(!ObserverRoom || !pc || !playerHp || playerHp.IsDead || localRideActive || localWatching ||
                Time.unscaledTime<nextObserverSample) return;
            nextObserverSample=Time.unscaledTime+.10f;
            // Reuse the current fictional avatar presentation mode and anchor.
            GetAirState(out byte mode,out Vector3 anchor,out _);
            if(!ObserverMode(mode)) return;
            var rig=CameraRig.I;
            if(!rig || !rig.cam || !rig.cam.isActiveAndEnabled || rig.cam.orthographic) return;
            observerSequence=unchecked(observerSequence+1u);
            if(observerSequence==0) observerSequence=1;
            Transform view=rig.cam.transform;
            var frame=new ObserverFrame {sequence=observerSequence,mode=mode,
                offset=view.position-anchor,rotation=view.rotation,fov=rig.cam.fieldOfView};
            if(!ValidObserverView(frame)) return;
            if(nm.IsServer) RelayObserverView(nm.LocalClientId,frame);
            else using(var w=new FastBufferWriter(64,Allocator.Temp))
            {
                WriteObserverFrame(w,frame);
                nm.CustomMessagingManager.SendNamedMessage(ViewToHost,NetworkManager.ServerClientId,w,
                    NetworkDelivery.UnreliableSequenced);
            }
        }

        bool PresentObserverView(ulong owner,Transform anchor,byte mode)
        {
            if(!ObserverRoom || !anchor || !rideRig || !rideRig.cam || !SameTeam(owner,nm.LocalClientId) ||
                !observerFrames.TryGetValue(owner,out var frame) || frame.mode!=mode ||
                Time.unscaledTime-frame.received>.85f) return false;

            bool reset=displayedViewOwner!=owner || displayedViewAnchor!=anchor || displayedViewMode!=mode;
            if(reset)
            {
                displayedViewOwner=owner; displayedViewAnchor=anchor; displayedViewMode=mode;
                displayedOffset=frame.offset; displayedRotation=frame.rotation; displayedFov=frame.fov;
            }
            else
            {
                float blend=1f-Mathf.Exp(-20f*Mathf.Min(Time.unscaledDeltaTime,.10f));
                displayedOffset=Vector3.Lerp(displayedOffset,frame.offset,blend);
                displayedRotation=Quaternion.Slerp(displayedRotation,frame.rotation,blend);
                displayedFov=Mathf.Lerp(displayedFov,frame.fov,blend);
            }

            // Only the local read-only viewing camera is altered. Match the game
            // scene framing to the already displayed avatar, never to its controller.
            rideRig.cam.transform.SetPositionAndRotation(anchor.position+displayedOffset,displayedRotation);
            rideRig.cam.fieldOfView=displayedFov;
            return true;
        }

        void ObserverViewFallback()
        {
            ResetObserverPresentation();
            if(rideRig && rideRig.cam)
                rideRig.cam.fieldOfView=Mathf.Lerp(rideRig.cam.fieldOfView,rideFov,
                    1f-Mathf.Exp(-10f*Mathf.Min(Time.unscaledDeltaTime,.10f)));
        }
    }
}
