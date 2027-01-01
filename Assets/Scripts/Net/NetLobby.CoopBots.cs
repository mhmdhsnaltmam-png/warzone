using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        const string BotStateMessage = "wz_coop_bots_v1";
        const string BotDamageMessage = "wz_coop_bot_damage_v1";
        const int MaxCoopBots = 10;
        const float BotStateInterval = .2f;
        readonly Dictionary<EnemyAI, uint> hostBotIds = new Dictionary<EnemyAI, uint>();
        readonly Dictionary<uint, EnemyAI> hostBots = new Dictionary<uint, EnemyAI>();
        readonly Dictionary<uint, BotReplica> botReplicas = new Dictionary<uint, BotReplica>();
        readonly List<uint> removedBots = new List<uint>();
        readonly HashSet<uint> seenBots = new HashSet<uint>();
        readonly List<EnemyAI> fadingBotReplicas = new List<EnemyAI>();
        uint botGeneration, botRound, nextBotId = 1;
        bool hostBotsEnabled, receivedBotGeneration;
        float nextBotsSend;
        byte coopViewPhase,coopViewKills;
        ushort coopViewWave,coopViewSeconds;
        bool coopMatchFinished;

        internal static bool CoopPlayersLanded
        {
            get
            {
                var me=inst;
                if(!me || !InRoom || !me.nm || !me.nm.IsServer || !me.coopMode ||
                    !me.pc || !me.pc.GroundedNow || me.pc.Dropping || !me.playerHp || me.playerHp.IsDead || me.playerHp.IsDowned)return false;
                foreach(var pair in me.puppets)
                    if(pair.Value.rp && pair.Value.rp.Alive && !pair.Value.rp.Dropping &&
                        pair.Value.airMode==0 && Time.unscaledTime-pair.Value.last<=StaleStateSeconds)return true;
                return false;
            }
        }

        internal static bool CoopSpawnCenter(out Vector3 point)
        {
            point=default;
            var me=inst;
            if(!me || !InRoom || !me.nm || !me.nm.IsServer || !me.coopMode || me.roundEnding)return false;
            if(me.pc && me.playerHp && !me.playerHp.IsDead && me.pc.GroundedNow && !me.pc.Dropping &&
                !(JetFlight.Instance && JetFlight.Instance.Piloted) && !PlayerController.RemoteView)
            {point=me.pc.transform.position;return true;}
            foreach(var pair in me.puppets)
            {
                var p=pair.Value;
                if(p.rp && p.rp.Alive && !p.rp.Dropping && p.airMode==0 && Time.unscaledTime-p.last<=StaleStateSeconds)
                {point=p.pos;return true;}
            }
            return false;
        }

        string CoopStatus()
        {
            if(nm && nm.IsServer && coopDirector)
            {
                coopViewPhase=coopDirector.CoopPhase;
                coopViewWave=(ushort)Mathf.Clamp(coopDirector.CoopWave,0,65535);
                coopViewKills=(byte)Mathf.Clamp(coopDirector.CoopKilled,0,10);
                coopViewSeconds=(ushort)Mathf.Clamp(coopDirector.CoopSeconds,0,1800);
            }
            if(coopViewPhase==0)return "بانتظار هبوط الفريق";
            if(coopViewPhase==3)return "فاز الفريق • انتهى التحدي";
            string waveLabel=coopViewPhase==2?"الموجة الأخيرة":"الموجة "+coopViewWave;
            string timer=coopViewSeconds>0 ? string.Format("{0:00}:{1:00}",coopViewSeconds/60,coopViewSeconds%60):"00:00";
            return waveLabel+" • "+coopViewKills+"/10 • "+timer;
        }
        EnemyDirector coopDirector;

        class BotReplica
        {
            internal EnemyAI ai;
            internal Vector3 target;
            internal float yaw, health, maxHp, speed;
            internal EnemyState state;
        }

        void RegisterCoopBots()
        {
            if (nm.IsServer) nm.CustomMessagingManager.RegisterNamedMessageHandler(BotDamageMessage, ReceiveBotDamage);
            else nm.CustomMessagingManager.RegisterNamedMessageHandler(BotStateMessage, ReceiveBotSnapshot);
        }

        void ClearBotReplicas()
        {
            foreach (var pair in botReplicas)
                if (pair.Value.ai) { pair.Value.ai.gameObject.SetActive(false); Destroy(pair.Value.ai.gameObject); }
            botReplicas.Clear();
            foreach (EnemyAI bot in fadingBotReplicas)
                if (bot) { bot.gameObject.SetActive(false); Destroy(bot.gameObject); }
            fadingBotReplicas.Clear();
        }

        void ClearHostBots()
        {
            // Never remove remote human avatars; the director owns only AI characters.
            for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
            {
                EnemyAI bot = EnemyAI.All[i];
                if (!bot || bot.GetComponent<RemotePlayer>() != null) continue;
                bot.enabled = false;
                bot.gameObject.SetActive(false);
                Destroy(bot.gameObject);
            }
            hostBotIds.Clear(); hostBots.Clear(); nextBotId = 1;
        }

        void ResetCoopBots(bool offline)
        {
            ClearBotReplicas();
            if (hostBotsEnabled) ClearHostBots();
            hostBotsEnabled = false; receivedBotGeneration = false;
            botGeneration = botRound = 0; nextBotsSend = 0f;
            coopViewPhase=coopViewKills=0;coopViewWave=1;coopViewSeconds=1800;coopMatchFinished=false;
            coopDirector = FindFirstObjectByType<EnemyDirector>(FindObjectsInactive.Include);
            if (coopDirector) coopDirector.SetOnlineWave(offline, false);
        }

        void TickCoopBots()
        {
            if (!nm || !nm.IsListening || !InRoom || !handlersRegistered)
            {
                if (botReplicas.Count > 0 || fadingBotReplicas.Count > 0) ClearBotReplicas();
                return;
            }
            if (!nm.IsServer)
            {
                if (!coopMode || !teamsReady)
                {
                    if (botReplicas.Count > 0 || fadingBotReplicas.Count > 0) ClearBotReplicas();
                    receivedBotGeneration = false;
                    return;
                }
                fadingBotReplicas.RemoveAll(bot => !bot);
                foreach (var pair in botReplicas)
                {
                    BotReplica replica = pair.Value;
                    if (!replica.ai) continue;
                    float k = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
                    replica.ai.transform.position = Vector3.Lerp(replica.ai.transform.position, replica.target, k);
                    replica.ai.transform.rotation = Quaternion.Slerp(replica.ai.transform.rotation, Quaternion.Euler(0f, replica.yaw, 0f), k);
                    replica.ai.ApplyBotReplica(replica.health, replica.maxHp, replica.state, replica.speed, Time.deltaTime);
                }
                return;
            }
            bool active = coopMode && nm.ConnectedClientsIds.Count == 2;
            if (active != hostBotsEnabled || (active && botRound != roundId))
            {
                if (hostBotsEnabled || active) ClearHostBots();
                hostBotsEnabled = active;
                botRound = roundId; botGeneration++;
                nextBotsSend = 0f;
                coopViewPhase=coopViewKills=0;coopViewWave=1;coopViewSeconds=1800;
                if (!coopDirector) coopDirector = FindFirstObjectByType<EnemyDirector>(FindObjectsInactive.Include);
                if (coopDirector) coopDirector.SetOnlineWave(active, true);
            }
            if (!active || Time.unscaledTime < nextBotsSend) return;
            nextBotsSend = Time.unscaledTime + BotStateInterval;
            CollectHostBots();
            foreach (EnemyAI bot in hostBots.Values) if (bot) SelectBotTarget(bot);
            PublishBotSnapshot();
        }

        void CollectHostBots()
        {
            removedBots.Clear();
            foreach (var pair in hostBots)
                if (!pair.Value || pair.Value.IsDead || !pair.Value.gameObject.activeInHierarchy) removedBots.Add(pair.Key);
            foreach (uint id in removedBots)
            {
                EnemyAI bot = hostBots[id];
                hostBots.Remove(id); if (!ReferenceEquals(bot, null)) hostBotIds.Remove(bot);
            }
            foreach (EnemyAI bot in EnemyAI.All)
            {
                if (hostBots.Count >= MaxCoopBots) break;
                if (!bot || !bot.enabled || bot.IsDead || bot.GetComponent<RemotePlayer>() || hostBotIds.ContainsKey(bot)) continue;
                uint id = nextBotId++;
                hostBotIds.Add(bot, id); hostBots.Add(id, bot);
            }
        }

        void SelectBotTarget(EnemyAI bot)
        {
            if (!pc || !playerHp) return;
            float nearest = playerHp.IsDead || playerHp.IsDowned || pc.Dropping ? float.PositiveInfinity :
                (pc.transform.position - bot.transform.position).sqrMagnitude;
            Puppet peer = null;
            ulong selected = 0;
            foreach (var pair in puppets)
            {
                Puppet candidate = pair.Value;
                if (!candidate.rp || !candidate.rp.Alive || candidate.rp.Dropping || IsRescueDowned(pair.Key) || candidate.airMode != 0 ||
                    !candidate.hp || !candidate.t || Time.unscaledTime - candidate.last > StaleStateSeconds) continue;
                float d = (candidate.pos - bot.transform.position).sqrMagnitude;
                if (d < nearest) { nearest = d; peer = candidate; selected = pair.Key; }
            }
            if (peer == null)
            {
                bot.SetCoopTarget(pc.transform, playerHp, pc.EyeHeight, pc.stance, pc.IsMoving, false, null);
                return;
            }
            Stance stance = peer.rp.Prone ? Stance.Prone : peer.rp.Crouched ? Stance.Crouch : Stance.Stand;
            float height = peer.rp.Prone ? .65f : peer.rp.Crouched ? 1.15f : 1.6f;
            bot.SetCoopTarget(peer.t, peer.hp, height, stance, peer.spd > .1f, true,
                amount => { if (hostBotsEnabled && nm && nm.IsServer && nm.ConnectedClients.ContainsKey(selected)) SendHit(selected, amount); });
        }

        void PublishBotSnapshot()
        {
            foreach (ulong client in nm.ConnectedClientsIds)
            {
                if (client == nm.LocalClientId) continue;
                using (var writer = new FastBufferWriter(512, Allocator.Temp))
                {
                    writer.WriteValueSafe(roundId); writer.WriteValueSafe(botGeneration);
                    CoopStatus();
                    writer.WriteValueSafe(coopViewPhase);writer.WriteValueSafe(coopViewWave);
                    writer.WriteValueSafe(coopViewKills);writer.WriteValueSafe(coopViewSeconds);
                    writer.WriteValueSafe((byte)hostBots.Count);
                    foreach (var pair in hostBots)
                    {
                        EnemyAI bot = pair.Value;
                        writer.WriteValueSafe(pair.Key); writer.WriteValueSafe((byte)bot.skill);
                        writer.WriteValueSafe((byte)bot.state); writer.WriteValueSafe(bot.transform.position);
                        writer.WriteValueSafe(bot.transform.eulerAngles.y);
                        writer.WriteValueSafe(bot.BotHealth); writer.WriteValueSafe(bot.BotMaxHealth);
                        writer.WriteValueSafe(bot.BotMotion);
                    }
                    nm.CustomMessagingManager.SendNamedMessage(BotStateMessage, client, writer, NetworkDelivery.UnreliableSequenced);
                }
            }
        }

        void ReceiveBotSnapshot(ulong sender, FastBufferReader reader)
        {
            if (!InRoom || !nm || nm.IsServer || !coopMode || !teamsReady || !pc || !playerHp ||
                sender != NetworkManager.ServerClientId || !reader.TryBeginRead(15)) return;
            reader.ReadValueSafe(out uint epoch); reader.ReadValueSafe(out uint generation);
            reader.ReadValueSafe(out byte phase);reader.ReadValueSafe(out ushort wave);
            reader.ReadValueSafe(out byte kills);reader.ReadValueSafe(out ushort seconds);
            reader.ReadValueSafe(out byte count);
            if (epoch != roundId || phase>3 || wave<1 || kills>10 || seconds>1800 || count > MaxCoopBots || !reader.TryBeginRead(count * 34)) return;
            if (receivedBotGeneration && generation < botGeneration) return;
            if (!receivedBotGeneration || generation != botGeneration)
            {
                ClearBotReplicas(); receivedBotGeneration = true; botGeneration = generation;
            }
            coopViewPhase=phase;coopViewWave=wave;coopViewKills=kills;coopViewSeconds=seconds;
            EnemyDirector.Wave=wave;
            seenBots.Clear();
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out uint id); reader.ReadValueSafe(out byte level); reader.ReadValueSafe(out byte pose);
                reader.ReadValueSafe(out Vector3 pos); reader.ReadValueSafe(out float yaw);
                reader.ReadValueSafe(out float hp); reader.ReadValueSafe(out float maxHp); reader.ReadValueSafe(out float speed);
                if (id == 0 || !seenBots.Add(id) || level > (byte)EnemySkill.Veteran || pose > (byte)EnemyState.Dead ||
                    !(pos.sqrMagnitude < 16000000f) || !(Mathf.Abs(yaw) <= 360f) || !(hp > 0f && hp <= maxHp && maxHp <= 200f) ||
                    !(speed >= 0f && speed < 20f)) return;
                if (!botReplicas.TryGetValue(id, out BotReplica replica) || !replica.ai)
                {
                    var root = new GameObject("CoopBot_" + id);
                    root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                    EnemyAI ai = root.AddComponent<EnemyAI>();
                    ai.Setup((EnemySkill)level, pc, playerHp);
                    ai.enabled = false;
                    ai.BotHealthComponent.ForwardReplicaDamage = (amount, source) => { RequestBotDamage(id, amount); return true; };
                    replica = new BotReplica { ai = ai }; botReplicas[id] = replica;
                }
                replica.target = pos; replica.yaw = yaw;
                replica.health = hp; replica.maxHp = maxHp; replica.speed = speed; replica.state = (EnemyState)pose;
            }
            removedBots.Clear();
            foreach (var pair in botReplicas) if (!seenBots.Contains(pair.Key)) removedBots.Add(pair.Key);
            foreach (uint id in removedBots)
            {
                BotReplica old = botReplicas[id];
                if (old.ai)
                {
                    old.ai.ApplyBotReplica(0f, old.maxHp, EnemyState.Dead, 0f, 0f);
                    fadingBotReplicas.Add(old.ai);
                    Destroy(old.ai.gameObject, 1.5f);
                }
                botReplicas.Remove(id);
            }
        }

        void RequestBotDamage(uint id, float value)
        {
            if (!nm || !nm.IsListening || nm.IsServer || !coopMode || !receivedBotGeneration ||
                !InRoom || !(value > 0f && value <= 200f) || roundEnding) return;
            using (var writer = new FastBufferWriter(16, Allocator.Temp))
            {
                writer.WriteValueSafe(roundId); writer.WriteValueSafe(botGeneration);
                writer.WriteValueSafe(id); writer.WriteValueSafe(value);
                nm.CustomMessagingManager.SendNamedMessage(BotDamageMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        void ReceiveBotDamage(ulong sender, FastBufferReader reader)
        {
            if (!nm || !nm.IsServer || !InRoom || !hostBotsEnabled || nm.ConnectedClientsIds.Count != 2 ||
                roundEnding || IsRescueDowned(sender) || !nm.ConnectedClients.ContainsKey(sender) || !reader.TryBeginRead(16)) return;
            reader.ReadValueSafe(out uint epoch); reader.ReadValueSafe(out uint generation);
            reader.ReadValueSafe(out uint id); reader.ReadValueSafe(out float value);
            if (epoch != roundId || generation != botGeneration || !(value > 0f && value <= 200f) ||
                !puppets.TryGetValue(sender, out var player) || !player.rp || !player.rp.Alive ||
                Time.unscaledTime - player.last > StaleStateSeconds ||
                !hostBots.TryGetValue(id, out EnemyAI bot) || !bot || bot.IsDead ||
                !bot.BotHealthComponent) return;
            bot.BotHealthComponent.Damage(value, player.t.gameObject);
        }
    }
}
