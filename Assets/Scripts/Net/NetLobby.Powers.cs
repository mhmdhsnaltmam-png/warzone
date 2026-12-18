using System.Collections.Generic;
using System.Security.Cryptography;
using Unity.Netcode;
using Unity.Collections;
using UnityEngine;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        const string PowerMessage="wz_power_1";
        readonly Dictionary<ulong,uint> counters=new Dictionary<ulong,uint>();
        readonly Dictionary<ulong,float> gates=new Dictionary<ulong,float>();
        ulong challenge;
        uint localCounter;
        PowerField powers;

        void ResetPowers()
        {
            if (GameUI.Instance) GameUI.Instance.LockPowers();
            if (powers) powers.ClearAll();
            counters.Clear(); gates.Clear();
            localCounter=0;
            challenge=nm!=null && nm.IsListening && nm.IsServer ?
                System.BitConverter.ToUInt64(System.Guid.NewGuid().ToByteArray(),0) : 0;
        }

        static byte[] Payload(ulong nonce,ulong id,uint epoch,uint serial,byte type,Vector3 point)
        {
            using(var stream=new System.IO.MemoryStream())
            using(var w=new System.IO.BinaryWriter(stream))
            {
                w.Write(nonce); w.Write(id); w.Write(epoch); w.Write(serial); w.Write(type);
                w.Write(point.x); w.Write(point.y); w.Write(point.z);
                return stream.ToArray();
            }
        }

        internal static void CastPower(byte type,Vector3 point,RSA key)
        {
            var lobby=inst;
            if (key==null || !lobby || !lobby.pc || lobby.pc.Dropping || !lobby.powers || !PowerField.Allowed(type)) return;
            if (!InRoom) { lobby.powers.Cast(type,point,0); return; }
            if (!lobby.handlersRegistered || !lobby.nm.IsListening || lobby.challenge==0)
            { Toast("انتظر اتصال المضيف"); return; }
            var id=lobby.nm.LocalClientId;
            uint serial=++lobby.localCounter;
            var sig=PowerKey.Sign(key,Payload(lobby.challenge,id,lobby.roundId,serial,type,point));
            if (lobby.nm.IsServer) { lobby.AcceptPower(id,serial,type,point,sig); return; }
            using(var w=new FastBufferWriter(300,Allocator.Temp))
            {
                w.WriteValueSafe(serial); w.WriteValueSafe(type); w.WriteValueSafe(point);
                w.WriteBytesSafe(sig,256);
                lobby.nm.CustomMessagingManager.SendNamedMessage(PowerMessage,NetworkManager.ServerClientId,w,NetworkDelivery.ReliableSequenced);
            }
        }

        void AcceptPower(ulong sender,uint serial,byte type,Vector3 point,byte[] proof)
        {
            if (!PowerField.Allowed(type) || challenge==0 || roundEnding || !(point.sqrMagnitude<10000000f) ||
                (counters.TryGetValue(sender,out var prev) && serial<=prev) ||
                (gates.TryGetValue(sender,out var next) && Time.unscaledTime<next)) return;
            Vector3 origin;
            if (sender==nm.LocalClientId)
            {
                if (!pc || !pc.isActiveAndEnabled || pc.Dropping || !playerHp || playerHp.IsDead) return;
                origin=pc.transform.position;
            }
            else
            {
                if (!puppets.TryGetValue(sender,out var peer) || !peer.rp || !peer.rp.Alive ||
                    peer.rp.Dropping || peer.airMode!=0 || Time.unscaledTime-peer.last>1f) return;
                origin=peer.pos;
            }
            gates[sender]=Time.unscaledTime+.45f;
            if ((point-origin).sqrMagnitude>165f*165f ||
                !PowerKey.Verify(Payload(challenge,sender,roundId,serial,type,point),proof)) return;
            counters[sender]=serial;
            gates[sender]=Time.unscaledTime+1.1f;
            if (!powers.Cast(type,point,0)) return;
            foreach(ulong id in nm.ConnectedClientsIds)
                if(id!=nm.LocalClientId) SendPower(id,type,point,0);
        }

        void SendPower(ulong id,byte type,Vector3 p,float age)
        {
            using(var w=new FastBufferWriter(40,Allocator.Temp))
            {
                w.WriteValueSafe(roundId); w.WriteValueSafe(challenge); w.WriteValueSafe(type);
                w.WriteValueSafe(p); w.WriteValueSafe(age);
                w.WriteValueSafe(nm.ServerTime.Time);
                nm.CustomMessagingManager.SendNamedMessage(PowerMessage,id,w,NetworkDelivery.ReliableSequenced);
            }
        }

        void SyncPowers(ulong id)
        {
            SendPower(id,255,Vector3.zero,0);
            for(int i=0;i<powers.Count;i++)
            {
                var item=powers.At(i);
                SendPower(id,item.type,item.point,Time.time-item.start);
            }
        }

        void ReceivePower(ulong sender,FastBufferReader r)
        {
            if (!InRoom || !powers || roundEnding) return;
            if(nm.IsServer)
            {
                if(!r.TryBeginRead(273)) return;
                r.ReadValueSafe(out uint serial); r.ReadValueSafe(out byte skill); r.ReadValueSafe(out Vector3 point);
                var sig=new byte[256]; r.ReadBytesSafe(ref sig,256);
                AcceptPower(sender,serial,skill,point,sig);
                return;
            }
            if(sender!=NetworkManager.ServerClientId || !r.TryBeginRead(29)) return;
            r.ReadValueSafe(out uint epoch); r.ReadValueSafe(out ulong nonce); r.ReadValueSafe(out byte type);
            r.ReadValueSafe(out Vector3 p); r.ReadValueSafe(out float age);
            if(epoch!=roundId) return;
            if (r.Length-r.Position >= 8)
            {
                r.ReadValueSafe(out double sent);
                age += Mathf.Max(0f,(float)(nm.ServerTime.Time-sent));
            }
            if(type==255) { challenge=nonce; powers.ClearAll(); return; }
            if(nonce==challenge && nonce!=0 && PowerField.Allowed(type) && age>=0 && age<PowerField.Lifetime && p.sqrMagnitude<10000000f)
                powers.Cast(type,p,age);
        }
    }
}
