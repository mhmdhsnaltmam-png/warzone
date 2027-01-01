using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        const string RescueCommand="wz_rescue_command_v1",RescueRoster="wz_rescue_roster_v1",RescueResult="wz_rescue_result_v1";
        const float KnockDuration=120f,RescueDuration=5f,RescueReach=2.5f;
        const ulong NoRescuer=ulong.MaxValue;
        readonly Dictionary<ulong,KnockRecord> knocks=new Dictionary<ulong,KnockRecord>();
        readonly List<ulong> finishedKnocks=new List<ulong>();
        bool localDownApplied,localDownConfirmed;
        float nextKnockSnapshot,localKnockPendingUntil,nextRescueUi;
        ulong rescueOffer=NoRescuer;
        Button rescueButton;
        Text rescueButtonText,rescueHud;
        class KnockRecord
        {
            internal float until,started;
            internal ulong rescuer=NoRescuer;
        }

        internal static bool IsRescueDowned(ulong id)=>inst && inst.knocks.ContainsKey(id);

        void RegisterRescue()
        {
            if(nm.IsServer)nm.CustomMessagingManager.RegisterNamedMessageHandler(RescueCommand,ReceiveRescueCommand);
            else
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(RescueRoster,ReceiveKnockRoster);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(RescueResult,ReceiveRescueResult);
            }
        }

        bool AliveMember(ulong id)
        {
            if(!nm)return false;
            if(id==nm.LocalClientId)return playerHp && !playerHp.IsDead;
            return puppets.TryGetValue(id,out var peer) && peer.rp && peer.rp.Alive &&
                Time.unscaledTime-peer.last<=StaleStateSeconds;
        }

        bool HasHealthyTeammate(ulong id)
        {
            foreach(var pair in teams)
                if(SameTeam(id,pair.Key) && AliveMember(pair.Key) && !knocks.ContainsKey(pair.Key))return true;
            return false;
        }

        bool GroundPosition(ulong id,out Vector3 pos)
        {
            pos=default;
            if(id==nm.LocalClientId)
            {
                if(!pc || !pc.isActiveAndEnabled || !pc.GroundedNow || pc.Dropping || pc.OnTransport || PlayerController.RemoteView ||
                    TrainingCar.Instance || (JetFlight.Instance && JetFlight.Instance.Piloted) || IsRidePassenger(id))return false;
                pos=pc.transform.position;return true;
            }
            if(puppets.TryGetValue(id,out var peer) && peer.rp && peer.rp.Alive && peer.airMode==0 &&
                !peer.rp.Dropping && !peer.rp.Boarded && !IsRidePassenger(id) && Time.unscaledTime-peer.last<.8f)
            {pos=peer.pos;return true;}
            return false;
        }

        bool TryLocalKnock(Health hp,GameObject source)
        {
            if(!InRoom || !nm || !nm.IsListening || !handlersRegistered || !teamsReady || !teamMode || roundEnding ||
                hp!=playerHp || hp.IsDowned || !GroundPosition(nm.LocalClientId,out _) ||
                !HasHealthyTeammate(nm.LocalClientId))return false;
            localDownConfirmed=false;localKnockPendingUntil=Time.unscaledTime+8f;
            if(nm.IsServer)
            {
                if(!HostKnock(nm.LocalClientId))return false;
                localDownConfirmed=true;
            }
            else SendRescueCommand(0,nm.LocalClientId);
            return true;
        }

        bool HostKnock(ulong id)
        {
            if(!nm || !nm.IsServer || !InRoom || roundEnding || !teamMode || !teamsReady ||
                !nm.ConnectedClients.ContainsKey(id) || !AliveMember(id) || !GroundPosition(id,out _) || !HasHealthyTeammate(id))return false;
            if(!knocks.ContainsKey(id))knocks[id]=new KnockRecord {until=Time.unscaledTime+KnockDuration};
            PublishKnockRoster();
            return true;
        }

        bool RescueReachable(ulong rescuer,ulong target)
        {
            if(rescuer==target || !SameTeam(rescuer,target) || knocks.ContainsKey(rescuer) || !knocks.ContainsKey(target) ||
                !AliveMember(rescuer) || !AliveMember(target) || !GroundPosition(rescuer,out var a) || !GroundPosition(target,out var b))return false;
            return (a-b).sqrMagnitude<=RescueReach*RescueReach && Mathf.Abs(a.y-b.y)<1.3f;
        }

        void HostStartRescue(ulong rescuer,ulong target)
        {
            if(roundEnding || !RescueReachable(rescuer,target) || !knocks.TryGetValue(target,out var record) ||
                record.rescuer!=NoRescuer || Time.unscaledTime>=record.until)return;
            foreach(var pair in knocks)if(pair.Value.rescuer==rescuer)return;
            record.rescuer=rescuer;record.started=Time.unscaledTime;
            PublishKnockRoster();
        }

        void HostCancelRescue(ulong rescuer,ulong target)
        {
            if(knocks.TryGetValue(target,out var record) && record.rescuer==rescuer)
            {record.rescuer=NoRescuer;record.started=0f;PublishKnockRoster();}
        }

        void SendRescueCommand(byte action,ulong target)
        {
            if(!nm || !nm.IsListening || !InRoom || !handlersRegistered)return;
            if(nm.IsServer)
            {
                if(action==1)HostStartRescue(nm.LocalClientId,target);
                else if(action==2)HostCancelRescue(nm.LocalClientId,target);
                return;
            }
            using(var w=new FastBufferWriter(16,Allocator.Temp))
            {
                w.WriteValueSafe(roundId);w.WriteValueSafe(action);w.WriteValueSafe(target);
                nm.CustomMessagingManager.SendNamedMessage(RescueCommand,NetworkManager.ServerClientId,w,NetworkDelivery.ReliableSequenced);
            }
        }

        void ReceiveRescueCommand(ulong sender,FastBufferReader reader)
        {
            if(!nm || !nm.IsServer || !InRoom || !nm.ConnectedClients.ContainsKey(sender) || !reader.TryBeginRead(13))return;
            reader.ReadValueSafe(out uint epoch);reader.ReadValueSafe(out byte action);reader.ReadValueSafe(out ulong target);
            if(epoch!=roundId || roundEnding)return;
            if(action==0 && target==sender)
            {
                if(!HostKnock(sender))SendRescueResult(sender,false);
            }
            else if(action==1)HostStartRescue(sender,target);
            else if(action==2)HostCancelRescue(sender,target);
        }

        void SendRescueResult(ulong target,bool revived)
        {
            if(target==nm.LocalClientId){ApplyLocalRescueResult(revived);return;}
            if(!nm.ConnectedClients.ContainsKey(target))return;
            using(var w=new FastBufferWriter(8,Allocator.Temp))
            {
                w.WriteValueSafe(roundId);w.WriteValueSafe(revived);
                nm.CustomMessagingManager.SendNamedMessage(RescueResult,target,w,NetworkDelivery.ReliableSequenced);
            }
        }

        void ReceiveRescueResult(ulong sender,FastBufferReader r)
        {
            if(!nm || nm.IsServer || sender!=NetworkManager.ServerClientId || !r.TryBeginRead(5))return;
            r.ReadValueSafe(out uint epoch);r.ReadValueSafe(out bool revived);
            if(epoch!=roundId)return;
            knocks.Remove(nm.LocalClientId);ApplyLocalRescueResult(revived);
        }

        void ApplyLocalRescueResult(bool revived)
        {
            if(!playerHp || !playerHp.IsDowned)return;
            if(revived){playerHp.ReviveDowned(30f);Toast("تم إنعاشك • 30 صحة");}
            else playerHp.FinishDowned();
            localDownConfirmed=false;localKnockPendingUntil=0f;
            ApplyDownPresentation();
        }

        void PublishKnockRoster()
        {
            if(!nm || !nm.IsServer || !InRoom || !handlersRegistered)return;
            foreach(ulong client in nm.ConnectedClientsIds)
            {
                if(client==nm.LocalClientId)continue;
                using(var w=new FastBufferWriter(128,Allocator.Temp))
                {
                    w.WriteValueSafe(roundId);w.WriteValueSafe((byte)knocks.Count);
                    foreach(var item in knocks)
                    {
                        KnockRecord k=item.Value;
                        w.WriteValueSafe(item.Key);w.WriteValueSafe(k.rescuer);
                        w.WriteValueSafe(Mathf.Clamp(k.until-Time.unscaledTime,0f,KnockDuration));
                        w.WriteValueSafe(k.rescuer==NoRescuer?0f:Mathf.Clamp(Time.unscaledTime-k.started,0f,RescueDuration));
                    }
                    nm.CustomMessagingManager.SendNamedMessage(RescueRoster,client,w,NetworkDelivery.ReliableSequenced);
                }
            }
        }

        void ReceiveKnockRoster(ulong sender,FastBufferReader r)
        {
            if(!nm || nm.IsServer || sender!=NetworkManager.ServerClientId || !InRoom || !r.TryBeginRead(5))return;
            r.ReadValueSafe(out uint epoch);r.ReadValueSafe(out byte count);
            if(epoch!=roundId || count>NetConfig.MaxPlayers || !r.TryBeginRead(count*24))return;
            var next=new Dictionary<ulong,KnockRecord>();
            for(int i=0;i<count;i++)
            {
                r.ReadValueSafe(out ulong id);r.ReadValueSafe(out ulong rescuer);
                r.ReadValueSafe(out float remaining);r.ReadValueSafe(out float progress);
                if(next.ContainsKey(id) || !(remaining>=0f && remaining<=KnockDuration) || !(progress>=0f && progress<=RescueDuration))return;
                next.Add(id,new KnockRecord{until=Time.unscaledTime+remaining,rescuer=rescuer,started=Time.unscaledTime-progress});
            }
            knocks.Clear();foreach(var pair in next)knocks.Add(pair.Key,pair.Value);
            if(knocks.ContainsKey(nm.LocalClientId))localDownConfirmed=true;
        }

        void TickRescue()
        {
            if(!nm || !nm.IsListening || !InRoom || !handlersRegistered)return;
            if(nm.IsServer && !roundEnding)
            {
                bool changed=false;finishedKnocks.Clear();
                foreach(var pair in knocks)
                {
                    ulong id=pair.Key;KnockRecord record=pair.Value;
                    if(!nm.ConnectedClients.ContainsKey(id) || Time.unscaledTime>=record.until || !HasHealthyTeammate(id))
                    {finishedKnocks.Add(id);continue;}
                    if(record.rescuer!=NoRescuer)
                    {
                        if(!RescueReachable(record.rescuer,id)){record.rescuer=NoRescuer;record.started=0f;changed=true;}
                        else if(Time.unscaledTime-record.started>=RescueDuration){finishedKnocks.Add(id);continue;}
                    }
                }
                foreach(ulong id in finishedKnocks)
                {
                    KnockRecord record=knocks[id];
                    bool revived=record.rescuer!=NoRescuer && Time.unscaledTime-record.started>=RescueDuration &&
                        Time.unscaledTime<record.until && RescueReachable(record.rescuer,id);
                    knocks.Remove(id);SendRescueResult(id,revived);changed=true;
                }
                if(changed || (knocks.Count>0 && Time.unscaledTime>=nextKnockSnapshot))
                {nextKnockSnapshot=Time.unscaledTime+.5f;PublishKnockRoster();}
            }
            if(!nm.IsServer && playerHp && playerHp.IsDowned && !localDownConfirmed &&
                localKnockPendingUntil>0f && Time.unscaledTime>=localKnockPendingUntil)ApplyLocalRescueResult(false);
            ApplyDownPresentation();
            if(Time.unscaledTime>=nextRescueUi){nextRescueUi=Time.unscaledTime+.2f;RefreshRescueUi();}
        }

        void ApplyDownPresentation()
        {
            bool down=playerHp && playerHp.IsDowned;
            if(down==localDownApplied)return;
            localDownApplied=down;
            if(pc)pc.SetRescueDowned(down);
            if(GameUI.Instance)GameUI.Instance.SetRescueHud(down);
            if(roomWeapons)
            {
                roomWeapons.PressFire(false);roomWeapons.SetAim(false);
                roomWeapons.enabled=!down && playerHp && !playerHp.IsDead;
                roomWeapons.ShowHolder(!down && playerHp && !playerHp.IsDead);
            }
            if(!down && pc && playerHp && !playerHp.IsDead && pc.stance==Stance.Prone)pc.ToggleProne();
        }

        void ResetRescue()
        {
            knocks.Clear();localDownConfirmed=false;localKnockPendingUntil=0f;nextKnockSnapshot=nextRescueUi=0f;
            if(playerHp && playerHp.IsDowned)playerHp.ReviveDowned(30f);
            ApplyDownPresentation();
            if(rescueButton)rescueButton.gameObject.SetActive(false);
            if(rescueHud)rescueHud.gameObject.SetActive(false);
        }

        void BuildRescueUi(Transform canvas)
        {
            var anchor=new Vector2(.5f,1f);
            rescueHud=MakeText(canvas,"",new Vector2(0,-309),new Vector2(600,50),30,new Color(1f,.73f,.34f));
            rescueButton=MakeButton(canvas,"إنعاش الزميل",anchor,anchor,new Vector2(0,-365),new Vector2(300,65),new Color(.15f,.55f,.35f),30);
            rescueButtonText=rescueButton.GetComponentInChildren<Text>();
            rescueButton.onClick.AddListener(()=>{
                if(rescueOffer==NoRescuer || !nm)return;
                if(knocks.TryGetValue(rescueOffer,out var record))
                    SendRescueCommand(record.rescuer==nm.LocalClientId?(byte)2:(byte)1,rescueOffer);
            });
            rescueHud.gameObject.SetActive(false);rescueButton.gameObject.SetActive(false);
        }

        void RefreshRescueUi()
        {
            if(!rescueHud || !rescueButton || !nm)return;
            bool down=playerHp && playerHp.IsDowned;
            string label="";
            rescueOffer=NoRescuer;
            if(down)
            {
                if(knocks.TryGetValue(nm.LocalClientId,out var own))
                    label=own.rescuer==NoRescuer ? "بانتظار الإنقاذ • "+Mathf.CeilToInt(Mathf.Max(0f,own.until-Time.unscaledTime))+" ث" :
                        "جاري إنعاشك • "+Mathf.CeilToInt(Mathf.Max(0f,RescueDuration-(Time.unscaledTime-own.started)))+" ث";
                else label="جارٍ تأكيد حالة الإصابة...";
            }
            else if(InRoom && !roundEnding)
            {
                foreach(var pair in knocks)
                {
                    if(!RescueReachable(nm.LocalClientId,pair.Key))continue;
                    if(pair.Value.rescuer!=NoRescuer && pair.Value.rescuer!=nm.LocalClientId)continue;
                    rescueOffer=pair.Key;
                    rescueButtonText.text=ArabicText.Fix(pair.Value.rescuer==nm.LocalClientId?"إلغاء الإنعاش":"إنعاش الزميل");
                    if(pair.Value.rescuer==nm.LocalClientId)label="جاري الإنعاش • "+Mathf.CeilToInt(Mathf.Max(0f,RescueDuration-(Time.unscaledTime-pair.Value.started)))+" ث";
                    break;
                }
            }
            rescueHud.text=ArabicText.Fix(label);
            rescueHud.gameObject.SetActive(label.Length>0);
            rescueButton.gameObject.SetActive(rescueOffer!=NoRescuer);
        }
    }
}
