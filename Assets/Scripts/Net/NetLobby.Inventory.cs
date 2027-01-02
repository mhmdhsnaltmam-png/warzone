using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Unity.Services.Authentication;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        // The host owns crate claims. Existing gameplay still spends locally.
        // A complete owner-only snapshot replaces the host mirror atomically.
        const string BagMessage="wz_bag_v1";
        const byte BagHello=1, BagResume=2, BagUpdate=3, BagAck=4;
        const int BagSlots=Arsenal.GreenIndex+1;
        const int ReceiptStart=7+2*BagSlots, BagWords=ReceiptStart+5;
        const int BagHeader=1+4+8+8;

        sealed class BagAccount
        {
            internal readonly int[] Values=new int[BagWords];
            internal readonly List<byte> Grants=new List<byte>();
            internal readonly int[] Issued=new int[5];
            internal void Grant(byte index)
            {
                int word=index>>5, bit=1<<(index&31);
                if((Issued[word]&bit)!=0) return;
                Issued[word]|=bit;
                Grants.Add(index);
            }
            internal ulong Revision, Connection, Owner;
        }

        readonly Dictionary<Guid,BagAccount> bagAccounts=new Dictionary<Guid,BagAccount>();
        readonly Dictionary<ulong,BagAccount> bagPeers=new Dictionary<ulong,BagAccount>();
        readonly int[] bagScratch=new int[BagWords];
        readonly int[] bagMirror=new int[BagWords];
        readonly int[] bagCache=new int[BagWords];
        string bagCacheSession, bagScope;
        uint bagCacheRound;
        ulong bagCacheRevision;
        byte[] bagKey;
        ulong bagConnection, bagRevision, bagAck, bagClient;
        uint bagEpoch;
        bool bagReady;
        float nextBagSend;

        void ResetBagSession()
        {
            bagPeers.Clear();
            bagAccounts.Clear();
            bagKey=null;
            bagReady=false;
            bagConnection=bagAck=bagRevision=0;
            nextBagSend=0;
            // Retain only the last local snapshot for the same room and round.
        }

        void BeginBag()
        {
            bagClient=nm.LocalClientId;
            bagEpoch=roundId;
            bagConnection=BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0) | 1UL;
            bagReady=nm.IsServer;
            bagRevision=bagAck=0;
            nextBagSend=0;
            if(nm.IsServer) return;
            // Never use the transient NGO client ID as a reconnect credential.
            // Scope the private resume ticket to the signed-in profile and room.
            string key="wz.bag."+AuthenticationService.Instance.PlayerId+"."+session.Id;
            bagScope=key;
            string ticket=session.Id+".";
            string saved=PlayerPrefs.GetString(key,"");
            if(!saved.StartsWith(ticket,StringComparison.Ordinal) ||
                !Guid.TryParseExact(saved.Substring(ticket.Length),"N",out Guid resume))
            {
                resume=Guid.NewGuid();
                PlayerPrefs.SetString(key,ticket+resume.ToString("N"));
                PlayerPrefs.Save();
            }
            bagKey=resume.ToByteArray();
            // Recover a last, unacknowledged pause/leave snapshot after process restart.
            // Never let a disk checkpoint replace a newer in-memory revision.
            string checkpoint=PlayerPrefs.GetString(key+".pending","");
            if(checkpoint.Length==0) return;
            byte[] bytes;
            try { bytes=Convert.FromBase64String(checkpoint); }
            catch(FormatException) { return; }
            if(bytes.Length!=12+BagWords*4 || BitConverter.ToUInt32(bytes,0)!=roundId) return;
            ulong revision=BitConverter.ToUInt64(bytes,4);
            if(revision==0 || revision>=(ulong)long.MaxValue ||
                (bagCacheSession==key && bagCacheRound==roundId && revision<=bagCacheRevision)) return;
            System.Buffer.BlockCopy(bytes,12,bagScratch,0,BagWords*4);
            if(!ValidBag(bagScratch)) return;
            Array.Copy(bagScratch,bagCache,BagWords);
            bagCacheSession=key;
            bagCacheRound=roundId;
            bagCacheRevision=revision;
        }

        void OnApplicationPause(bool paused)
        {
            if(paused) CheckpointBag();
        }

        void CheckpointBag()
        {
            if(!InRoom || roundEnding || !bagReady || bagKey==null || bagEpoch!=roundId) return;
            if(nm && nm.IsConnectedClient) PublishBag();
            if(bagAck==bagRevision || bagCacheSession!=bagScope || bagCacheRound!=roundId) return;
            var bytes=new byte[12+BagWords*4];
            System.Buffer.BlockCopy(BitConverter.GetBytes(roundId),0,bytes,0,4);
            System.Buffer.BlockCopy(BitConverter.GetBytes(bagCacheRevision),0,bytes,4,8);
            System.Buffer.BlockCopy(bagCache,0,bytes,12,BagWords*4);
            PlayerPrefs.SetString(bagScope+".pending",Convert.ToBase64String(bytes));
            PlayerPrefs.Save();
        }

        void TickBag()
        {
            if(!InRoom || !nm || !nm.IsListening || !handlersRegistered || session==null || roundEnding || !roomWeapons || roomWeapons.slots==null ||
                roomWeapons.slots.Length!=BagSlots || !GameUI.Instance || !grenadeSource ||
                WeaponCrates.Count>160 || (!nm.IsServer && (!nm.IsConnectedClient ||
                !cratesSynced || awaitingZoneEntry || entryPending))) return;
            if(bagConnection==0 || bagClient!=nm.LocalClientId || bagEpoch!=roundId) BeginBag();
            if(bagReady) PublishBag();
            else if(Time.unscaledTime>=nextBagSend)
            {
                nextBagSend=Time.unscaledTime+1f;
                SendBag(NetworkManager.ServerClientId,BagHello,bagConnection,0,null,null);
            }
        }

        static bool Received(int[] data,int index) =>
            (data[ReceiptStart+(index>>5)] & (1<<(index&31)))!=0;

        void CaptureBag(int[] dst)
        {
            dst[0]=GameUI.Instance.InventoryDoses;
            dst[1]=grenadeSource.Count;
            dst[2]=roomWeapons.InventoryMask;
            dst[3]=roomWeapons.index;
            dst[4]=roomWeapons.CarriedIndex;
            dst[5]=roomWeapons.InventorySeries;
            dst[6]=roomWeapons.RiflesUnlocked?1:0;
            for(int i=0;i<BagSlots;i++)
            {
                var slot=roomWeapons.slots[i];
                dst[7+2*i]=slot.mag;
                dst[8+2*i]=slot.reserve;
            }
            Array.Clear(dst,ReceiptStart,5);
            for(int i=0;i<WeaponCrates.Count;i++)
                if(WeaponCrates.HasReceipt(i)) dst[ReceiptStart+(i>>5)]|=1<<(i&31);
        }

        void PublishBag()
        {
            if(!bagReady || bagEpoch!=roundId || !nm || !nm.IsListening || session==null ||
                !roomWeapons || !grenadeSource || !GameUI.Instance || bagClient!=nm.LocalClientId) return;
            CaptureBag(bagScratch);
            bool changed=bagRevision==0;
            for(int i=0;i<BagWords && !changed;i++) changed=bagScratch[i]!=bagMirror[i];
            if(changed)
            {
                Array.Copy(bagScratch,bagMirror,BagWords);
                bagRevision++;
                if(!nm.IsServer)
                {
                    Array.Copy(bagMirror,bagCache,BagWords);
                    bagCacheSession=bagScope;
                    bagCacheRound=roundId;
                    bagCacheRevision=bagRevision;
                }
            }
            if(nm.IsServer || (bagAck==bagRevision && !changed) ||
                (!changed && Time.unscaledTime<nextBagSend)) return;
            nextBagSend=Time.unscaledTime+.8f;
            if(!nm.IsConnectedClient) return;
            try { SendBag(NetworkManager.ServerClientId,BagUpdate,bagConnection,bagRevision,bagMirror,null); }
            catch(InvalidOperationException error)
            {
                // A disconnect can race the final frame. Leave the snapshot unacknowledged.
                Debug.LogWarning("[Bag] Pending update: "+error.Message);
            }
        }

        void SendBag(ulong target,byte kind,ulong connection,ulong revision,int[] values,List<byte> grants)
        {
            using(var w=new FastBufferWriter(512,Allocator.Temp))
            {
                w.WriteValueSafe(kind);
                w.WriteValueSafe(roundId);
                w.WriteValueSafe(connection);
                w.WriteValueSafe(revision);
                if(kind==BagHello)
                    for(int i=0;i<16;i++) w.WriteValueSafe(bagKey[i]);
                if(values!=null)
                    for(int i=0;i<BagWords;i++) w.WriteValueSafe(values[i]);
                if(grants!=null)
                {
                    w.WriteValueSafe((byte)grants.Count);
                    foreach(byte index in grants) w.WriteValueSafe(index);
                }
                nm.CustomMessagingManager.SendNamedMessage(BagMessage,target,w,NetworkDelivery.ReliableSequenced);
            }
        }

        static bool ValidBag(int[] data)
        {
            if(data[3]<0 || data[3]>=BagSlots || data[4]<-1 || data[4]>=BagSlots ||
                (data[5]!=-1 && (data[5]<Arsenal.First || data[5]>=Arsenal.GreenIndex)) ||
                data[6]<0 || data[6]>1) return false;
            for(int i=0;i<ReceiptStart;i++)
                if((i<2 || i>=7) && (data[i]<0 || data[i]>1000000)) return false;
            return true;
        }

        bool CompatibleCheckpoint(byte[] grants)
        {
            for(int i=0;i<160;i++)
            {
                if(Received(bagScratch,i) && !Received(bagCache,i)) return false;
                if(Received(bagCache,i) && Array.IndexOf(grants,(byte)i)<0) return false;
            }
            return true;
        }

        void ReceiveBag(ulong sender,FastBufferReader r)
        {
            if(!InRoom || !nm || session==null || !r.TryBeginRead(BagHeader)) return;
            r.ReadValueSafe(out byte kind);
            r.ReadValueSafe(out uint epoch);
            r.ReadValueSafe(out ulong connection);
            r.ReadValueSafe(out ulong revision);
            if(epoch!=roundId || connection==0) return;
            if(nm.IsServer)
            {
                if(sender==nm.LocalClientId || !nm.ConnectedClients.ContainsKey(sender)) return;
                if(kind==BagHello && r.Length-r.Position==16)
                {
                    var bytes=new byte[16];
                    for(int i=0;i<16;i++) r.ReadValueSafe(out bytes[i]);
                    var key=new Guid(bytes);
                    if(key==Guid.Empty) return;
                    if(!bagAccounts.TryGetValue(key,out var account))
                    {
                        if(bagPeers.ContainsKey(sender)) return;
                        account=new BagAccount();
                        bagAccounts.Add(key,account);
                    }
                    if(bagPeers.TryGetValue(sender,out var existing))
                    {
                        if(existing!=account || existing.Connection!=connection) return;
                    }
                    else
                    {
                        if(account.Connection!=0)
                        {
                            if(nm.ConnectedClients.ContainsKey(account.Owner)) return;
                            bagPeers.Remove(account.Owner);
                        }
                        account.Owner=sender;
                        account.Connection=connection;
                        bagPeers.Add(sender,account);
                    }
                    SendBag(sender,BagResume,connection,account.Revision,account.Values,account.Grants);
                    return;
                }
                if(kind!=BagUpdate || revision==0 || revision>=(ulong)long.MaxValue || r.Length-r.Position!=4*BagWords ||
                    !bagPeers.TryGetValue(sender,out var peer) || peer.Connection!=connection) return;
                if(revision>peer.Revision)
                {
                    for(int i=0;i<BagWords;i++) r.ReadValueSafe(out bagScratch[i]);
                    if(!ValidBag(bagScratch)) return;
                    // No receipt can disappear or be invented by another owner.
                    for(int i=0;i<peer.Issued.Length;i++)
                    {
                        int received=bagScratch[ReceiptStart+i];
                        if((received & ~peer.Issued[i])!=0) return;
                        if((peer.Values[ReceiptStart+i] & ~received)!=0) return;
                    }
                    Array.Copy(bagScratch,peer.Values,BagWords);
                    peer.Revision=revision;
                }
                SendBag(sender,BagAck,connection,peer.Revision,null,null);
                return;
            }
            if(sender!=NetworkManager.ServerClientId || connection!=bagConnection || epoch!=bagEpoch) return;
            if(kind==BagAck && revision<=bagRevision && revision>bagAck) bagAck=revision;
            if(kind!=BagResume || bagReady || !GameUI.Instance || !roomWeapons || !grenadeSource || !cratesSynced || r.Length-r.Position<4*BagWords+1) return;
            for(int i=0;i<BagWords;i++) r.ReadValueSafe(out bagScratch[i]);
            r.ReadValueSafe(out byte count);
            if(count>WeaponCrates.Count || r.Length-r.Position!=count) return;
            var pending=new byte[count];
            for(int i=0;i<count;i++)
            {
                r.ReadValueSafe(out pending[i]);
                if(pending[i]>=WeaponCrates.Count || Array.IndexOf(pending,pending[i],0,i)>=0) return;
            }
            // A link can drop between local consumption and the host's acknowledgement.
            if(revision!=0 && bagCacheSession==bagScope && bagCacheRound==epoch && bagCacheRevision>revision &&
                CompatibleCheckpoint(pending))
            {
                Array.Copy(bagCache,bagScratch,BagWords);
                revision=bagCacheRevision;
            }
            if(revision!=0)
            {
                if(!ValidBag(bagScratch)) return;
                roomWeapons.RestoreInventory(bagScratch);
                GameUI.Instance.RestoreSupplies(bagScratch[0],bagScratch[1]);
                foreach(byte index in pending)
                {
                    if(Received(bagScratch,index)) WeaponCrates.RestoreReceipt(index);
                    else WeaponCrates.Apply(index,WeaponCrates.Taken,true,false,true);
                }
            }
            bagRevision=revision;
            // Force publication even for an empty bag and retire any pre-reconnect ACK.
            bagAck=0;
            Array.Clear(bagMirror,0,BagWords);
            bagMirror[3]=int.MinValue;
            bagReady=true;
            PublishBag();
        }
    }
}
