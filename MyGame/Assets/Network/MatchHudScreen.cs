using MyGame.Backend.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace MyGame.Network
{
    /// <summary>
    /// HUD of the match scene (Assets/UI/MatchHud.uxml): room name, connection state, a button back to the lobby,
    /// and a few dev buttons (Host / pod) for opening the Game scene directly without the lobby.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class MatchHudScreen : MonoBehaviour
    {
        public Launcher launcher;

        private VisualElement matchPanel;
        private VisualElement devPanel;
        private Label matchTitle;
        private Label matchState;
        private Label status;
        private Button leaveButton;
        private Button lobbyButton;
        private ScrollView scoreList;
        private Label scoreEmpty;
        private Label inviteTitle;
        private VisualElement inviteFriends;
        private int builtBoard = -1;
        private int builtSocial = -1;
        private VisualElement card;
        private Label hint;
        private string lastSignature = "";

        // The HUD is hidden while playing so that Space (jump) never presses a button. Esc / Tab opens the menu and the scoreboard.
        private bool menuOpen;
        private bool wasRunning;
        private float hintUntil;
        private bool lastVisible = true;

        private void OnEnable()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            card = root.Q<VisualElement>("hud-card");
            hint = root.Q<Label>("hud-hint");
            hint.pickingMode = PickingMode.Ignore;

            // Buttons take no keyboard focus: Space / Enter never activates one (the mouse still works).
            root.Query<Button>().ForEach(button => button.focusable = false);
            matchPanel = root.Q<VisualElement>("match-panel");
            devPanel = root.Q<VisualElement>("dev-panel");
            matchTitle = root.Q<Label>("match-title");
            matchState = root.Q<Label>("match-state");
            status = root.Q<Label>("status");
            leaveButton = root.Q<Button>("leave-button");
            lobbyButton = root.Q<Button>("lobby-button");
            scoreList = root.Q<ScrollView>("score-list");
            scoreEmpty = root.Q<Label>("score-empty");
            inviteTitle = root.Q<Label>("invite-title");
            inviteFriends = root.Q<VisualElement>("invite-friends");

            leaveButton.clicked += () => launcher.LeaveRoom();
            root.Q<Button>("host-button").clicked += () => launcher.BeginHost();
            root.Q<Button>("pod-button").clicked += () => launcher.BeginPod();
            lobbyButton.clicked += () =>
            {
                // The Game scene was opened directly: return to the lobby if already logged in, otherwise load the lobby scene to log in.
                UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(MatchSession.LobbyScene);
            };
            lastSignature = "";
            lastVisible = true;
            builtBoard = builtSocial = -1;
        }

        private void Update()
        {
            if (launcher == null)
            {
                return;
            }

            bool running = launcher.ClientRunning || launcher.ServerRunning;

            if (running && !wasRunning)
            {
                menuOpen = false;
                hintUntil = Time.unscaledTime + 10f;
            }

            wasRunning = running;
            if (running && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab)))
            {
                menuOpen = !menuOpen;
            }

            // Playing: hide the HUD unless the menu is open. Not playing yet (connecting / dev): show it, so state and errors are visible.
            bool visible = !running || menuOpen;
            if (visible != lastVisible)
            {
                lastVisible = visible;
                card.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible)
                {
                    // Drop any leftover focus so that no key can activate a hidden element.
                    GetComponent<UIDocument>().rootVisualElement.panel?.focusController?.focusedElement?.Blur();
                }
            }

            hint.style.display = running && !menuOpen && Time.unscaledTime < hintUntil ? DisplayStyle.Flex : DisplayStyle.None;

            RoomJoiner joiner = RoomJoiner.Instance;
            string notice = joiner != null ? joiner.Status ?? "" : "";
            bool error = joiner != null && joiner.IsError;

            string summary = running ? launcher.ConnectionSummary + "|" + launcher.PodSummary : "";
            int boardVersion = joiner != null ? joiner.BoardVersion : 0;
            int socialVersion = joiner != null ? joiner.SocialVersion : 0;
            string signature = $"{running}|{menuOpen}|{MatchSession.FromLobby}|{MatchSession.Room}|{summary}|{notice}|{error}|{boardVersion}|{socialVersion}";
            if (signature == lastSignature)
            {
                return;
            }

            lastSignature = signature;

            Show(matchPanel, running);
            Show(devPanel, !running && !MatchSession.FromLobby);

            matchTitle.text = string.IsNullOrEmpty(MatchSession.Room) ? "In a match" : $"Room {MatchSession.Room}";
            matchState.text = launcher.PodRunning ? launcher.PodSummary + "\n" + launcher.ConnectionSummary : (running ? launcher.ConnectionSummary : "");
            leaveButton.text = MatchSession.FromLobby ? "Leave room (back to the lobby)" : "Stop";

            status.text = notice;
            status.EnableInClassList("error", error);

            if (joiner != null && builtBoard != joiner.BoardVersion)
            {
                builtBoard = joiner.BoardVersion;
                RebuildBoard(joiner);
            }

            if (joiner != null && builtSocial != joiner.SocialVersion)
            {
                builtSocial = joiner.SocialVersion;
                RebuildInvites(joiner);
            }
        }

        private void RebuildBoard(RoomJoiner joiner)
        {
            scoreList.Clear();
            int rank = 0;
            foreach (ScoreEntry entry in joiner.Board)
            {
                rank++;
                var row = new VisualElement();
                row.AddToClassList("score-row");
                if (string.Equals(entry.Name, joiner.LoggedInAs, System.StringComparison.OrdinalIgnoreCase))
                {
                    row.AddToClassList("me");
                }

                var rankLabel = new Label(rank.ToString());
                rankLabel.AddToClassList("score-rank");
                row.Add(rankLabel);

                var name = new Label(entry.Name);
                name.AddToClassList("score-name");
                row.Add(name);

                var steps = new Label($"step {entry.Steps}");
                steps.AddToClassList("score-steps");
                row.Add(steps);

                var best = new Label($"record {entry.Best}");
                best.AddToClassList("score-best");
                row.Add(best);
                scoreList.Add(row);
            }

            Show(scoreEmpty, joiner.Board.Count == 0);
        }

        /// <summary>Friends who are online but not in this room get an Invite button.</summary>
        private void RebuildInvites(RoomJoiner joiner)
        {
            inviteFriends.Clear();
            int count = 0;
            if (joiner.Social != null)
            {
                foreach (FriendInfo friend in joiner.Social.Friends)
                {
                    if (!friend.Online || friend.Room == MatchSession.Room)
                    {
                        continue;
                    }

                    string who = friend.Name;
                    var row = new VisualElement();
                    row.AddToClassList("friend-row");
                    var name = new Label(friend.Name);
                    name.AddToClassList("friend-name");
                    row.Add(name);
                    var invite = new Button(() => _ = joiner.Invite(who)) { text = "Invite" };
                    invite.AddToClassList("button");
                    invite.AddToClassList("small");
                    row.Add(invite);
                    inviteFriends.Add(row);
                    count++;
                }
            }

            Show(inviteTitle, count > 0);
        }

        private static void Show(VisualElement element, bool visible)
        {
            if (element != null)
            {
                element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }
    }
}
