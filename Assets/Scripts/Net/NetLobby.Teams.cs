using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone.Net
{
    // Optional two-player teams in the existing four-player private room.
    // The host owns membership; clients only request changes during the training phase.
    public partial class NetLobby
    {
        const string TeamSnapshotMessage = "wz_teams_v1";
        const string TeamChoiceMessage = "wz_team_choice_v1";
        const byte TeamA = 1, TeamB = 2, NoTeam = 0;
        const int TeamCapacity = 2;
        readonly Dictionary<ulong, byte> teams = new Dictionary<ulong, byte>(NetConfig.MaxPlayers);
        readonly List<ulong> teamDeparted = new List<ulong>(NetConfig.MaxPlayers);
        bool createTeamMode, teamMode, teamsReady, coopMode;
        float nextTeamSnapshot, nextTeamUi;
        byte winningTeam;
        Text teamModeText, teamRosterText, teamChoiceText, teamHudText;
        Button teamModeButton, teamChoiceButton;
        readonly Text[] teamTags = new Text[NetConfig.MaxPlayers - 1];
        RectTransform teamCanvas;

        internal static bool IsTeammate(ulong other)
        {
            return inst && inst.nm && InRoom && inst.teamsReady &&
                inst.SameTeam(inst.nm.LocalClientId, other);
        }

        bool SameTeam(ulong a, ulong b)
        {
            return teamMode && a != b &&
                teams.TryGetValue(a, out byte first) && first != NoTeam &&
                teams.TryGetValue(b, out byte second) && first == second;
        }

        int CountTeam(byte team)
        {
            int count = 0;
            foreach (var pair in teams) if (pair.Value == team) count++;
            return count;
        }

        void ResetTeams(bool offline)
        {
            ResetTeamLocation();
            teams.Clear();
            teamMode = !offline && nm && nm.IsServer && createTeamMode;
            teamsReady = offline;
            coopMode = false;
            winningTeam = NoTeam;
            nextTeamSnapshot = nextTeamUi = 0f;
            RefreshTeamUi();
        }

        void RegisterTeams()
        {
            RegisterTeamLocation();
            if (nm.IsServer)
                nm.CustomMessagingManager.RegisterNamedMessageHandler(TeamChoiceMessage, OnTeamChoice);
            else
                nm.CustomMessagingManager.RegisterNamedMessageHandler(TeamSnapshotMessage, OnTeamSnapshot);
        }

        bool ReconcileTeams()
        {
            if (!nm || !nm.IsServer) return false;
            bool nextCoop = nm.ConnectedClientsIds.Count == 2;
            bool nextTeamMode = nextCoop || createTeamMode;
            bool changed = !teamsReady || coopMode != nextCoop || teamMode != nextTeamMode;
            if (coopMode != nextCoop || teamMode != nextTeamMode) teams.Clear();
            coopMode = nextCoop;
            teamMode = nextTeamMode;
            teamDeparted.Clear();
            foreach (var pair in teams) if (!nm.ConnectedClients.ContainsKey(pair.Key)) teamDeparted.Add(pair.Key);
            foreach (ulong id in teamDeparted) { teams.Remove(id); changed = true; }
            // Assign host first, then keep existing squads stable for late joins.
            if (nm.ConnectedClients.ContainsKey(nm.LocalClientId) && !teams.ContainsKey(nm.LocalClientId))
            {
                teams[nm.LocalClientId] = teamMode ? TeamA : NoTeam;
                changed = true;
            }
            foreach (ulong id in nm.ConnectedClientsIds)
            {
                if (teams.ContainsKey(id)) continue;
                teams[id] = !teamMode ? NoTeam : CountTeam(TeamA) < TeamCapacity ? TeamA : TeamB;
                changed = true;
            }
            teamsReady = true;
            return changed;
        }

        void PublishTeams()
        {
            if (!nm || !nm.IsServer || !handlersRegistered || !InRoom) return;
            ReconcileTeams();
            foreach (ulong id in nm.ConnectedClientsIds)
            {
                if (id == nm.LocalClientId) continue;
                using (var writer = new FastBufferWriter(64, Allocator.Temp))
                {
                    writer.WriteValueSafe(roundId);
                    writer.WriteValueSafe(teamMode);
                    writer.WriteValueSafe(coopMode);
                    writer.WriteValueSafe((byte)teams.Count);
                    foreach (var pair in teams) { writer.WriteValueSafe(pair.Key); writer.WriteValueSafe(pair.Value); }
                    nm.CustomMessagingManager.SendNamedMessage(TeamSnapshotMessage, id, writer, NetworkDelivery.ReliableSequenced);
                }
            }
        }

        void OnTeamSnapshot(ulong sender, FastBufferReader reader)
        {
            if (!InRoom || !nm || nm.IsServer || sender != NetworkManager.ServerClientId || !reader.TryBeginRead(7)) return;
            reader.ReadValueSafe(out uint epoch);
            reader.ReadValueSafe(out bool enabled);
            reader.ReadValueSafe(out bool cooperative);
            reader.ReadValueSafe(out byte count);
            if (epoch != roundId || count > NetConfig.MaxPlayers || !reader.TryBeginRead(count * 9)) return;
            var next = new Dictionary<ulong, byte>(NetConfig.MaxPlayers);
            int a = 0, b = 0;
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ulong id);
                reader.ReadValueSafe(out byte group);
                if (next.ContainsKey(id) || (enabled ? group != TeamA && group != TeamB : group != NoTeam)) return;
                if (group == TeamA && ++a > TeamCapacity || group == TeamB && ++b > TeamCapacity) return;
                next.Add(id, group);
            }
            if (!next.ContainsKey(nm.LocalClientId) || (cooperative && (!enabled || count != 2 || a != 2))) return;
            teams.Clear();
            foreach (var pair in next) teams.Add(pair.Key, pair.Value);
            teamMode = enabled; coopMode = cooperative; teamsReady = true;
            RefreshTeamUi();
        }

        bool MayChangeTeam => InRoom && !coopMode && !zoneLive && !roundEnding;

        void ChangeTeam(ulong sender, byte desired)
        {
            if (!nm || !nm.IsServer || !teamMode || !MayChangeTeam ||
                !nm.ConnectedClients.ContainsKey(sender) || (desired != TeamA && desired != TeamB)) return;
            ReconcileTeams();
            if (!teams.TryGetValue(sender, out byte old) || old == desired) return;
            if (CountTeam(desired) >= TeamCapacity) { PublishTeams(); return; }
            teams[sender] = desired;
            PublishTeams();
            RefreshTeamUi();
        }

        void OnTeamChoice(ulong sender, FastBufferReader reader)
        {
            if (!nm || !nm.IsServer || !reader.TryBeginRead(5)) return;
            reader.ReadValueSafe(out uint epoch);
            reader.ReadValueSafe(out byte desired);
            if (epoch == roundId) ChangeTeam(sender, desired);
        }

        void RequestOtherTeam()
        {
            if (!nm || !teamsReady || !teamMode || !MayChangeTeam || !teams.TryGetValue(nm.LocalClientId, out byte own)) return;
            byte desired = own == TeamA ? TeamB : TeamA;
            if (CountTeam(desired) >= TeamCapacity) { Toast("الفريق الآخر ممتلئ"); return; }
            if (nm.IsServer) { ChangeTeam(nm.LocalClientId, desired); return; }
            using (var writer = new FastBufferWriter(8, Allocator.Temp))
            {
                writer.WriteValueSafe(roundId); writer.WriteValueSafe(desired);
                nm.CustomMessagingManager.SendNamedMessage(TeamChoiceMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        void TickTeams()
        {
            if (nm && nm.IsListening && handlersRegistered && InRoom && nm.IsServer)
            {
                bool changed = ReconcileTeams();
                if (changed || Time.unscaledTime >= nextTeamSnapshot)
                {
                    nextTeamSnapshot = Time.unscaledTime + 5f;
                    PublishTeams();
                }
            }
            if (Time.unscaledTime >= nextTeamUi)
            {
                nextTeamUi = Time.unscaledTime + .25f;
                RefreshTeamUi();
            }
            UpdateTeamTags();
        }

        byte TeamOf(ulong id) => teams.TryGetValue(id, out byte t) ? t : NoTeam;
        bool TeamsCanStart => coopMode || !teamMode || (CountTeam(TeamA) > 0 && CountTeam(TeamB) > 0);

        bool EndTeamRound()
        {
            if (!teamsReady || (!TeamsCanStart && !zoneLive)) return false;
            if (coopMode)
            {
                bool anyAlive=false;
                foreach(var pair in teams)
                {
                    if(pair.Key==nm.LocalClientId)anyAlive|=playerHp && !playerHp.IsDead;
                    else if(!puppets.TryGetValue(pair.Key,out var member) || !member.rp)return false;
                    else anyAlive|=member.rp.Alive;
                }
                if(teams.Count!=2)return false;
                if(anyAlive && coopDirector && coopDirector.CoopVictory)
                {
                    winningTeam=TeamA;coopMatchFinished=true;return true;
                }
                if(anyAlive)return false;
                winningTeam=NoTeam;return true;
            }
            // A team wins only when every member of the other team is out.
            int aliveA = 0, aliveB = 0;
            foreach (var pair in teams)
            {
                bool alive = pair.Key == nm.LocalClientId ? playerHp != null && !playerHp.IsDead :
                    puppets.TryGetValue(pair.Key, out var peer) && peer.rp && peer.rp.Alive;
                // Await each member's initial movement state instead of declaring victory early.
                if (pair.Key != nm.LocalClientId && !puppets.ContainsKey(pair.Key)) return false;
                if (!alive) continue;
                if (pair.Value == TeamA) aliveA++;
                if (pair.Value == TeamB) aliveB++;
            }
            if (aliveA > 0 && aliveB > 0) return false;
            winningTeam = aliveA > 0 ? TeamA : aliveB > 0 ? TeamB : NoTeam;
            return true;
        }

        static string TeamName(byte group) => group == TeamA ? "الفريق أ" : group == TeamB ? "الفريق ب" : "فردي";

        void BuildTeamUi(Transform canvas)
        {
            teamCanvas = canvas as RectTransform;
            // Extend the existing room panel without overlapping its controls.
            panel.GetComponent<RectTransform>().sizeDelta = new Vector2(620, 700);
            var anchor = new Vector2(.5f, 1f);
            teamModeButton = MakeButton(panel.transform, "النمط: فردي", anchor, anchor,
                new Vector2(-130, -520), new Vector2(250, 55), new Color(.12f,.34f,.52f), 25);
            teamModeText = teamModeButton.GetComponentInChildren<Text>();
            teamModeButton.onClick.AddListener(() =>
            {
                if (InRoom || busy) return;
                createTeamMode = !createTeamMode;
                RefreshTeamUi();
            });
            teamChoiceButton = MakeButton(panel.transform, "تبديل الفريق", anchor, anchor,
                new Vector2(150, -520), new Vector2(240, 55), new Color(.12f,.42f,.32f), 25);
            teamChoiceText = teamChoiceButton.GetComponentInChildren<Text>();
            teamChoiceButton.onClick.AddListener(RequestOtherTeam);
            teamRosterText = MakeText(panel.transform, "", new Vector2(0,-581), new Vector2(580,94), 28, Color.white);
            teamHudText = MakeText(canvas, "", new Vector2(0,-196), new Vector2(660,35), 26, new Color(.2f,1f,.62f));
            for (int i = 0; i < teamTags.Length; i++)
            {
                Text t = MakeText(canvas, "", Vector2.zero, new Vector2(220,32), 24, new Color(.2f,1f,.62f));
                t.rectTransform.anchorMin = t.rectTransform.anchorMax = t.rectTransform.pivot = new Vector2(.5f,.5f);
                t.gameObject.SetActive(false);
                teamTags[i] = t;
            }
            RefreshTeamUi();
        }

        void RefreshTeamUi()
        {
            if (!teamModeText || !teamChoiceText || !teamRosterText || !teamHudText) return;
            bool selected = InRoom ? teamMode : createTeamMode;
            teamModeText.text = ArabicText.Fix("النمط: " + (coopMode ? "تعاون ضد البوتات" : selected ? "فرق" : "فردي"));
            teamModeButton.interactable = !InRoom && !busy;
            byte own = nm && InRoom && teamsReady ? TeamOf(nm.LocalClientId) : NoTeam;
            teamChoiceButton.interactable = selected && InRoom && teamsReady && MayChangeTeam && own != NoTeam;
            teamChoiceText.text = ArabicText.Fix(own == TeamA ? "انضم للفريق ب" : own == TeamB ? "انضم للفريق أ" : "تبديل الفريق");
            teamRosterText.text = ArabicText.Fix(!InRoom ? "الفرق: لاعبان في كل فريق" : !teamsReady ? "جاري مزامنة الفرق..." :
                selected ? TeamName(own) + "    |    أ " + CountTeam(TeamA) + "/2    ب " + CountTeam(TeamB) + "/2" : "غرفة فردية");
            teamHudText.gameObject.SetActive(InRoom && teamsReady && selected && own != NoTeam);
            if (teamHudText.gameObject.activeSelf)
                teamHudText.text = ArabicText.Fix(coopMode ? CoopStatus() : TeamName(own) + "  •  " + CountTeam(own) + "/2");
        }

        void UpdateTeamTags()
        {
            int shown = 0;
            Camera camera = teamMode && teamsReady && InRoom ? Camera.main : null;
            if (teamMode && teamsReady && InRoom && pc && nm && camera && teamCanvas && (!panel || !panel.activeSelf))
            {
                foreach (var pair in puppets)
                {
                    if (shown >= teamTags.Length) break;
                    var peer = pair.Value;
                    if (!SameTeam(nm.LocalClientId, pair.Key) || !peer.rp || !peer.rp.Alive ||
                        peer.rp.Boarded || !peer.t || peer.airMode != 0) continue;
                    Vector3 pos = peer.t.position + Vector3.up * 2.2f;
                    float distance = Vector3.Distance(pc.transform.position, pos);
                    if (distance > 200f) continue;
                    Vector3 screen = camera.WorldToScreenPoint(pos);
                    if (screen.z <= 0 || screen.x < 0 || screen.x > Screen.width || screen.y < 0 || screen.y > Screen.height) continue;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(teamCanvas, screen, null, out Vector2 local)) continue;
                    Text tag = teamTags[shown++];
                    if (!tag) continue;
                    tag.rectTransform.anchoredPosition = local;
                    tag.text = ArabicText.Fix("زميل • " + Mathf.RoundToInt(distance) + " م");
                    tag.gameObject.SetActive(true);
                }
            }
            for (int i = shown; i < teamTags.Length; i++) if (teamTags[i]) teamTags[i].gameObject.SetActive(false);
        }
    }
}
