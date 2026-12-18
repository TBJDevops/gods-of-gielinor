using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Client.State;
using Pantheon.Client.Units;
using UnityEngine;
using UnityEngine.UIElements;

namespace Pantheon.Client.UI
{
    /// <summary>
    /// The whole interface, built in code with UI Toolkit. This class holds the layers, opens and closes screens, and passes
    /// intents on to <see cref="GameClient"/>; each panel and screen is its own file in this folder (docs/10-ui.md).
    /// </summary>
    public sealed class Hud : MonoBehaviour
    {
        // What the player asks for; GameClient does it.
        public Action<int> OnBuy;
        public Action OnReroll, OnBuyXp, OnReady, OnSolo, OnLeave, OnQuit;
        public Action<bool> OnLock;
        /// <summary>The keys E and W, for the unit under the pointer.</summary>
        public Action OnSellHovered, OnMoveHovered;
        /// <summary>Look at a player's board; a negative seat goes back to the player's own.</summary>
        public Action<int> OnScout;
        public Action OnOnline, OnRanks;
        /// <summary>Plays a campaign chapter: campaign, chapter, difficulty, and whether to go on from its save.</summary>
        public Action<string, string, string, bool> OnChapter;
        /// <summary>Show a board behind the menu; null = the player's own.</summary>
        public Action<string> OnViewBoard;

        private Ui _ui;
        private PanelSettings _panel;
        private VisualElement _root, _game, _menu, _screens;
        private RoundBar _round;
        private ShopPanel _shop;
        private TraitsPanel _traits;
        private ChampionPanel _champion;
        private PlayersPanel _players;
        private FactionStrip _factions;
        private VisualElement _right;
        private ItemBag _bag;
        private FavorStrip _favors;
        private FightPanel _fight;
        private VisualElement _loot, _scout;
        private Label _scoutName;
        private Button _scoutBack;
        private VisualElement _side;
        private VersusBar _versus;
        private int _visit = -1;
        private Button _menuButton, _backToOffer, _chatButton;
        private bool _chatOpen;
        private float _lootUntil;
        private string _phase = "", _offerKey;
        private CampaignPanel _quest;
        private CampaignScreen _book;
        private StoryView _story;
        private VisualElement _hint;
        private Label _hintText;
        private VisualElement _detail;   // the unit or player kept open in the corner
        private Func<VisualElement> _detailContent;
        private float _detailAge;
        private Dialog _dialog;          // the window on top, if any
        private Dialog _offer;           // a choice the game is waiting for, under other windows
        private ProfileScreen _profileScreen;
        private GuideScreen _guideScreen;
        private UpdateTimer _update;
        public UpdateTimer Updates => _update;
        private Label _toast, _banner;
        private float _toastUntil, _bannerUntil;
        private bool _over;
        private string _message;
        private Label _link;
        private const string Waiting = "Waiting for the other players";
        /// <summary>A match of the platform: leaving has other consequences there.</summary>
        public bool Ranked;
        private Vector2Int _screenSize;

        public bool InMenu => _menu != null;
        public ItemBag Bag => _bag;
        public FightPanel Fight => _fight;
        public StoryView Story => _story;
        public CampaignScreen Book => _book;
        public RoundBar Round => _round;

        public void Init(Ui ui)
        {
            _ui = ui;
            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("PantheonTheme");
            _panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            Rescale();
            ui.Settings.Changed += Rescale;
            var doc = gameObject.AddComponent<UIDocument>();
            doc.panelSettings = _panel;
            _root = doc.rootVisualElement;
            _root.pickingMode = PickingMode.Ignore;
            _root.style.flexGrow = 1;
            Skin.Font(_root, "p12");
            // The keys belong to the game: Space and Enter don't press the button clicked last, and WASD don't walk over them.
            _root.RegisterCallback<NavigationSubmitEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown);
            _root.RegisterCallback<NavigationMoveEvent>(e => { e.StopPropagation(); _root.focusController.IgnoreEvent(e); }, TrickleDown.TrickleDown);

            _game = Layer();
            _screens = Layer();
            ui.Social = new SocialPanel(ui, _root);
            ui.Social.Root.style.display = DisplayStyle.None;
            _story = new StoryView(ui, _root);
            ui.Tip = new Tooltip(_root);
            ui.OpenGuide = ShowGuide;
            BuildGame();
            _game.style.display = DisplayStyle.None;

            _update = new UpdateTimer(ui, _root);

            _toast = Skin.Text(_root, "", Skin.Body, Skin.White, "b12");
            Skin.Abs(_toast, top: 124);
            _toast.style.alignSelf = Align.Center;
            _toast.style.backgroundColor = new Color(0.1f, 0.08f, 0.06f, 0.92f);
            Skin.Border(_toast, 2, Color.black);
            Skin.Pad(_toast, 10);
            _toast.style.paddingLeft = _toast.style.paddingRight = 18;
            _toast.style.display = DisplayStyle.None;
            _link = Skin.Text(_root, "", Skin.Head, Skin.Yellow, "b12");
            Skin.Abs(_link, top: 190);
            _link.style.alignSelf = Align.Center;
            _link.style.backgroundColor = new Color(0.1f, 0.08f, 0.06f, 0.92f);
            Skin.Border(_link, 2, Color.black);
            Skin.Pad(_link, 16);
            _link.style.display = DisplayStyle.None;
            ui.Say = text => Toast(text, 4f);
            _banner = Skin.Text(_root, "", 72, Skin.Yellow, "q8");
            Skin.Abs(_banner, top: 640); // below the fight
            _banner.style.alignSelf = Align.Center;
            _banner.style.display = DisplayStyle.None;
            _guideScreen = new GuideScreen(ui, Show, Close);
            _profileScreen = new ProfileScreen(ui, Show, Close);
            _book = new CampaignScreen(ui, Show, Close) { OnPlay = (c, ch, d, go) => OnChapter?.Invoke(c, ch, d, go) };
            ui.OpenCampaign = id => _book.Open(id);
        }

        /// <summary>Layouts are made for 1920x1080; the player's interface size comes on top of that.</summary>
        private void Rescale()
        {
            _screenSize = new Vector2Int(Screen.width, Screen.height);
            float fit = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            _panel.scale = Mathf.Max(0.4f, fit * _ui.Settings.UiScale / 100f);
        }

        private VisualElement Layer()
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            Skin.Abs(e, top: 0, left: 0, right: 0, bottom: 0);
            _root.Add(e);
            return e;
        }

        private void BuildGame()
        {
            _round = new RoundBar(_ui, _game);
            // The left column: traits, champion, favors. The item bag stands below it, beside the shop.
            var side = Skin.Column(_game);
            Skin.Abs(side, top: 6, left: 6);
            _traits = new TraitsPanel(_ui, side);
            _champion = new ChampionPanel(_ui, side);
            _favors = new FavorStrip(_ui, side);
            _right = Skin.Column(_game);
            Skin.Abs(_right, top: 6, right: 6);
            _right.style.width = 262;
            _side = side;
            _players = new PlayersPanel(_ui, _right) { OnClick = PinPlayer, OnVisit = () => VisitNext(1) };
            _versus = new VersusBar(_ui, _game) { OnClick = seat => Pin(() => PlayerCard.Build(_ui, seat), false) };
            _factions = new FactionStrip(_ui, _right);
            _quest = new CampaignPanel(_ui, _right) { OnChange = c => OnChange?.Invoke(c) };
            _fight = new FightPanel(_ui, _right);
            _shop = new ShopPanel(_ui, _game)
            {
                OverWorld = at => !IsOverUi(ToScreen(at)),
                OnBuy = slot => OnBuy?.Invoke(slot), OnReroll = () => OnReroll?.Invoke(), OnBuyXp = () => OnBuyXp?.Invoke(), OnReady = () => OnReady?.Invoke(),
                OnLock = () => OnLock?.Invoke(!_shop.Locked),
            };
            _menuButton = Skin.Button(_game, "Menu", ShowPause, 92, 42);
            Skin.Abs(_menuButton, right: 6, bottom: 4);
            _menuButton.style.marginRight = _menuButton.style.marginBottom = 0;
            _chatButton = Skin.Button(_game, "Chat", () => OpenChat(!_chatOpen), 92, 42);
            Skin.Abs(_chatButton, right: 6, bottom: 50);
            _chatButton.style.marginRight = _chatButton.style.marginBottom = 0;
            _bag = new ItemBag(_ui, _game, _game);
            Skin.Abs(_bag.Root, left: 6, bottom: 4);
            _shop.Root.RegisterCallback<GeometryChangedEvent>(_ => Arrange());
            _game.RegisterCallback<GeometryChangedEvent>(_ => Arrange());

            // Whose board is being looked at.
            var dock = Skin.Row(_game, Justify.Center);
            Skin.Abs(dock, bottom: 170, left: 246, right: 740); // beside the player's card
            _scout = Skin.Panel(dock, FlexDirection.Row, thin: true);
            _scout.style.alignItems = Align.Center;
            Skin.Button(_scout, "<", () => VisitNext(-1), 48, 44);
            _scoutName = Skin.Text(_scout, "", Skin.Body, Skin.Yellow, "b12");
            _scoutName.style.marginLeft = _scoutName.style.marginRight = 10;
            Skin.Button(_scout, ">", () => VisitNext(1), 48, 44);
            _scoutBack = Skin.Button(_scout, "", () => { if (Out) OnLeave?.Invoke(); else Visit(-1); }, 250, 44);
            _scout.style.display = DisplayStyle.None;

            // What the last monsters left behind.
            var found = Skin.Row(_game, Justify.Center);
            Skin.Abs(found, top: 210, left: 0, right: 0);
            _loot = Skin.Panel(found, FlexDirection.Column);
            _loot.style.alignItems = Align.Center;
            _loot.style.display = DisplayStyle.None;

            // What to do next, in the tutorial.
            var hints = Skin.Row(_game, Justify.Center);
            Skin.Abs(hints, top: 116, left: 0, right: 0);
            _hint = Skin.Panel(hints, FlexDirection.Row, thin: true);
            _hint.style.alignItems = Align.Center;
            _hint.style.maxWidth = 900;
            Skin.Pad(_hint, 14);
            Skin.Icon(_hint, Glyphs.Icon("bolt", new Color(1f, 0.85f, 0.2f)), 32).style.marginRight = 12;
            _hintText = Skin.Paragraph(_hint, "", Skin.Yellow, Skin.Body, "b12");
            _hintText.style.flexShrink = 1;
            _hint.style.display = DisplayStyle.None;

            _backToOffer = Skin.Button(_game, "", () => PeekBoard(false), 340, 58);
            Skin.Abs(_backToOffer, top: 128);
            _backToOffer.style.alignSelf = Align.Center;
            _backToOffer.style.color = Skin.Yellow;
            _backToOffer.style.display = DisplayStyle.None;

            _detail = Skin.Panel(_game, FlexDirection.Column);
            Skin.Abs(_detail, bottom: 158); // above the shop
            _detail.style.display = DisplayStyle.None;
            EventCallback<GeometryChangedEvent> fit = _ =>
            {
                // On a small screen with large text, a long card is shown smaller.
                float h = _detail.layout.height, room = _game.layout.height - 170;
                if (h > 1) _detail.style.scale = new Scale(Vector2.one * Mathf.Min(1f, room / h));
            };
            _detail.RegisterCallback(fit);
        }

        /// <summary>The bag and the Menu button stand beside the shop, or above it where there is no room.</summary>
        private void Arrange()
        {
            float side = _shop.Root.worldBound.xMin - _game.worldBound.xMin, h = _shop.Root.layout.height;
            if (float.IsNaN(side) || !(h > 1)) return;
            _bag.Root.style.bottom = side >= ItemBag.Width + 10 ? 4 : h + 10;
            _menuButton.style.bottom = side >= 92 + 12 ? 4 : h + 10;
            _chatButton.style.bottom = _menuButton.style.bottom.value.value + 46;
        }

        /// <summary>Beside the columns at the edges, never over them; on the side away from what it is about.</summary>
        private void PlaceDetail(bool left)
        {
            _detail.style.left = left ? 246 : StyleKeyword.Auto;
            _detail.style.right = left ? StyleKeyword.Auto : _right.style.width.value.value + 12;
            _detail.style.transformOrigin = new TransformOrigin(Length.Percent(left ? 0 : 100), Length.Percent(100));
        }

        // ---------------- windows ----------------

        /// <summary>Puts a window on screen, in place of the one that was open.</summary>
        public void Show(Dialog d)
        {
            _ui.Tip.Hide();
            _ui.Tip.Drop();
            bool first = _dialog == null;
            _dialog?.RemoveFromHierarchy();
            _dialog = d;
            _screens.Add(d);
            if (first) d.Enter();
            if (_menu != null) _menu.style.display = DisplayStyle.None;
        }

        /// <summary>Closes the open window: back to the menu, or to the game.</summary>
        public void Close()
        {
            _ui.Tip.Hide();
            _ui.Tip.Drop();
            _dialog?.RemoveFromHierarchy();
            _dialog = null;
            if (_menu != null) ShowMenu();
        }

        public void ShowMenu(string message = null)
        {
            bool arriving = _menu == null;
            CloseAll();
            _story.Clear();
            SetCampaign(null);
            SetHint(null);
            _ui.State = null;
            _game.style.display = DisplayStyle.None;
            OnViewBoard?.Invoke(null);
            _message = message;
            BuildMenu();
            if (arriving) Arrive();
        }

        /// <summary>What the player has to get past before the menu; null = signed in, or playing offline.</summary>
        public Func<VisualElement> Gate { get; private set; }

        public void SetGate(Func<VisualElement> gate)
        {
            Gate = gate;
            if (_menu == null) return; // in a game: it waits for the menu
            _dialog?.RemoveFromHierarchy();
            _dialog = null;
            _menu.RemoveFromHierarchy();
            BuildMenu();
            Arrive();
        }

        /// <summary>The menu's buttons come in one after the other.</summary>
        private void Arrive()
        {
            int i = 0;
            foreach (var b in _menu.Query<Button>().ToList()) Motion.Appear(b, -60, 0, 0.3f, 0.05f + 0.04f * i++);
        }

        private void BuildMenu()
        {
            if (Gate != null)
            {
                _menu = Gate();
                _screens.Insert(0, _menu);
                return;
            }
            _menu = MenuScreen.Build(_ui, new MenuScreen.Actions
            {
                Solo = () => OnSolo?.Invoke(), Online = () => OnOnline?.Invoke(), Campaign = () => _book.Open(), Guide = () => ShowGuide(null), Boards = () => ShowBoards(_ui.Profile.Board),
                Profile = () => ShowProfile(), Settings = ShowSettings, Quit = () => OnQuit?.Invoke(), Ranks = () => OnRanks?.Invoke(),
            }, _message);
            _screens.Insert(0, _menu);
        }

        // ---------------- friends and chat ----------------

        /// <summary>During a game: shows or hides friends and chat.</summary>
        public void OpenChat(bool on)
        {
            _chatOpen = on;
            if (on && _ui.InMatch) _ui.Social.Open(Net.ChatChannels.Match);
        }

        public void OpenTalk(string talk)
        {
            _chatOpen = true;
            _ui.Social.Open(talk);
            _ui.Social.FocusChat();
        }

        /// <summary>Somebody spoke. If the chat is not open, what concerns the player is shown for a moment.</summary>
        public void Heard(Net.SocialClient s, string talk)
        {
            var lines = s.Lines(talk);
            if (talk == Net.ChatChannels.Global || lines.Count == 0 || _ui.Social.Root.style.display == DisplayStyle.Flex) return;
            var l = lines[lines.Count - 1];
            if (l.From == s.You?.Id || (DateTime.UtcNow - l.AtUtc).TotalSeconds > 20) return;
            Toast((l.From == null ? "" : SocialPanel.Plain(l.Name) + ": ") + SocialPanel.Plain(l.Text), 5f);
        }

        /// <summary>In the menu it stands under the player's card, in a game beside the column on the right.</summary>
        private void PlaceSocial()
        {
            var root = _ui.Social.Root;
            bool online = _ui.Online != null, menu = _menu != null;
            bool show = online && Gate == null && (menu ? _dialog == null || _dialog.ShowsSocial : _chatOpen && _dialog == null && _ui.Online.Social != null);
            root.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            _chatButton.style.display = online && _ui.Online.Social != null ? DisplayStyle.Flex : DisplayStyle.None;
            _chatButton.style.color = _ui.Social.Calls ? Skin.Green : _chatOpen ? Skin.Yellow : Skin.Orange;
            bool full = online && _ui.Online.Social != null && _ui.Online.Social.Connected;
            Board.CameraRig.MenuCrowded = full;
            if (!show) return;
            Skin.Abs(root, right: menu ? 24 : _right.style.width.value.value + 14);
            root.style.top = menu ? 176 : StyleKeyword.Auto;
            root.style.bottom = !menu ? 168 : full ? 40 : StyleKeyword.Auto;
            root.style.height = menu ? StyleKeyword.Auto : 560;
            _ui.Social.Tick();
        }

        /// <summary>The account's rating after the game that just ended.</summary>
        public void ShowRating(int change, int now)
        {
            if (_over && _dialog != null) GameOverScreen.Rating(_dialog, change, now);
        }

        private void CloseAll()
        {
            _chatOpen = false;
            _over = false;
            _ui.Tip.Hide();
            _screens.Clear();
            _menu = null;
            _dialog = _offer = null;
            _offerKey = null;
            _backToOffer.style.display = _loot.style.display = DisplayStyle.None;
            _bag.Forget();
            _shop.Forget();
            _fight.Show(null, false);
            Unpin();
        }

        /// <summary>Builds the menu again after something on it has changed.</summary>
        public void RefreshMenu()
        {
            if (_menu == null || Gate != null) return; // nothing of the profile is on the login screen, and typing goes on
            _menu.RemoveFromHierarchy();
            BuildMenu();
            if (_dialog != null) _menu.style.display = DisplayStyle.None;
        }

        public void ShowGuide(string id) => _guideScreen.Open(id);

        public void ShowProfile(string tab = "icon", string pick = null) => _profileScreen.Open(tab, pick);

        public void ShowSettings()
        {
            bool playing = _menu == null;
            Show(SettingsScreen.Build(_ui, ShowSettings, playing ? (Action)ShowPause : Close));
        }

        public void ShowBoards(string viewing)
        {
            OnViewBoard?.Invoke(viewing);
            Show(BoardsScreen.Build(_ui, viewing, ShowBoards, Close));
        }

        /// <summary>The menu during a game.</summary>
        public void ShowPause()
        {
            var d = new Dialog("Menu", 380, back: Close);
            Skin.Button(d.Body, "Back to the game", Close, 336, 58, size: Skin.Body).style.marginLeft = 0;
            Skin.Button(d.Body, "Guide", () => ShowGuide(null), 336, 58, size: Skin.Body).style.marginLeft = 0;
            Skin.Button(d.Body, "Settings", ShowSettings, 336, 58, size: Skin.Body).style.marginLeft = 0;
            if (_ui.Campaign is CampaignInfo c)
                Skin.Button(d.Body, "Start the chapter again", () => OnChapter?.Invoke(c.Campaign.Id, c.Chapter.Id, c.Difficulty, false), 336, 58, size: Skin.Body).style.marginLeft = 0;
            Skin.Button(d.Body, _ui.Campaign != null ? "Save and leave" : "Leave the game", () =>
            {
                if (_ui.Campaign != null) { OnLeave?.Invoke(); return; } // it is saved
                var sure = new Dialog("Leave the game?", 560, back: Close);
                var t = Skin.Paragraph(sure.Body, Ranked ? "A bot plays on for you. If you stay away, you get no points for this game. Play online brings you back while it runs."
                    : "A bot takes your place. Points you earned so far are yours to keep.", Skin.White);
                t.style.unityTextAlign = TextAnchor.MiddleCenter;
                sure.Action("Stay", Close, 200);
                sure.Action("Leave", () => OnLeave?.Invoke(), 200);
                Show(sure);
            }, 336, 58, size: Skin.Body).style.marginLeft = 0;
            Show(d);
        }

        public void ShowPatronPick(IList<string> gods, Action<string> pick) => Offer(PickScreens.Patron(_ui, gods, god => { pick(god); CloseOffer(); Toast(Waiting, 30f); }));

        public void ShowChampionOffer(IList<string> offer, Action<string> pick)
        {
            var key = "champion " + string.Join(" ", offer);
            if (key == _offerKey) return;
            Offer(PickScreens.Champion(_ui, offer, id => { pick(id); CloseOffer(); }), "Choose a champion");
            _offerKey = key;
        }

        // ---------------- campaign ----------------

        /// <summary>The player wants to answer a choice again.</summary>
        public Action<CampaignInfo.Choice> OnChange;

        public void ShowChoice(CampaignInfo.Choice c, string round, Action<string> pick)
        {
            var key = "choice " + round + c.Name;
            if (key == _offerKey) return;
            Offer(PickScreens.Story(_ui, c, pick), c.Name);
            _offerKey = key;
        }

        /// <summary>The panels for a campaign instead of a lobby, or with null the other way round.</summary>
        public void SetCampaign(CampaignInfo c)
        {
            _ui.Campaign = c;
            _players.Root.style.display = _factions.Root.style.display = c == null ? DisplayStyle.Flex : DisplayStyle.None;
            _right.style.width = c == null ? 262 : CampaignPanel.Width;
            _round.SetChapter(c);
            _quest.Render(c, _phase == "combat");
            if (_ui.State != null && c != null) _shop.Render(_ui.State);
        }

        public void SetHint(string text)
        {
            _hintText.text = text ?? "";
            _hint.style.display = text == null ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void ShowChapterEnd(Dialog d)
        {
            CloseAll();
            _dialog = d;
            _over = true;
            _toast.style.display = _banner.style.display = DisplayStyle.None;
            _screens.Add(d);
        }

        /// <summary>A favor to choose, or the items one gives. Called with every state; the same offer stays as it is.</summary>
        public void ShowFavorOffer(IList<string> offer, int rerolls, Action<string> pick, Action reroll)
        {
            var key = "favor " + rerolls + string.Join(" ", offer);
            if (key == _offerKey) return;
            Offer(PickScreens.Favor(_ui, offer, rerolls, pick, reroll), "Choose a favor");
            _offerKey = key;
        }

        public void ShowItemOffer(IList<string> offer, Action<string> pick)
        {
            var key = "item " + string.Join(" ", offer);
            if (key == _offerKey) return;
            Offer(PickScreens.Items(_ui, offer, pick), "Choose an item");
            _offerKey = key;
        }

        /// <summary>The exchange is open: shows it, or brings it up to date.</summary>
        public void ShowExchange(Dictionary<string, object> msg, Action<int> pick)
        {
            if (!(_offer is ExchangeScreen ex))
            {
                Offer(ex = new ExchangeScreen(_ui, pick), "The Grand Exchange");
                _offerKey = "exchange";
            }
            ex.Set(msg);
        }

        /// <summary>Puts the choice aside to look at the board.</summary>
        public void PeekBoard(bool on)
        {
            if (_offer == null) return;
            _ui.Tip.Hide();
            _offer.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
            _backToOffer.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <param name="later">What the button says while the choice is put aside; null = it can't be.</param>
        private void Offer(Dialog d, string later = null)
        {
            CloseOffer();
            Unpin();
            if (_visit >= 0 && !Out) Visit(-1);
            if (later != null)
            {
                _backToOffer.text = later;
                d.Action("Look at the board", () => PeekBoard(true), 280);
            }
            _ui.Tip.Hide();
            _offer = d;
            _banner.style.display = DisplayStyle.None;
            _screens.Insert(0, d);
            d.Enter();
            if (_menu != null) _menu.style.display = DisplayStyle.None;
        }

        /// <summary>The choice was made (by a click, or by the server when time ran out).</summary>
        public void CloseOffer()
        {
            _offerKey = null;
            _backToOffer.style.display = DisplayStyle.None;
            if (_offer == null) return;
            _ui.Tip.Hide();
            _ui.Tip.Drop();
            _offer.RemoveFromHierarchy();
            _offer = null;
        }

        /// <summary>Does what a bottom button of the open window does (for the autopilot).</summary>
        public bool Press(string button)
        {
            if (_dialog == null || !_dialog.Actions.TryGetValue(button, out var go)) return false;
            go();
            return true;
        }

        public bool Offering => _offer != null;

        /// <param name="note">What becomes of the points.</param>
        public void ShowGameOver(List<Standing> places, string note, Action back)
        {
            CloseAll();
            _dialog = GameOverScreen.Build(_ui, places, note, back);
            _over = true;
            _toast.style.display = DisplayStyle.None;
            _screens.Add(_dialog);
        }

        // ---------------- live updates ----------------

        /// <param name="round">The round this phase is about (during combat: the round being fought).</param>
        public void SetPhase(string phase, int msLeft, string round, bool untimed = false)
        {
            if (_menu != null) CloseAll(); // the first phase: the game has begun
            _round.Set(phase, msLeft, round, untimed);
            if (_toast.text == Waiting) _toastUntil = 0.01f;
            bool planning = phase == "planning", playing = phase != "patron_pick";
            _phase = phase;
            if (_ui.Campaign != null) _quest.Render(_ui.Campaign, phase == "combat");
            _shop.SetPlanning(planning, planning || phase == "combat" && _ui.Campaign == null);
            _bag.SetOpen(planning);
            if (playing && !(phase == "exchange" && _offer is ExchangeScreen)) CloseOffer();
            else _champion.Root.style.display = DisplayStyle.None;
            foreach (var panel in new[] { _shop.Root, _traits.Root, _right, _bag.Root }) panel.style.display = playing ? DisplayStyle.Flex : DisplayStyle.None;
            _game.style.display = DisplayStyle.Flex;
            Unpin();
            HideForOut();
            SetVersus(-1, -1);
            SetVisit(Out ? _visit : -1);
        }

        /// <summary>The shop also works during a fight. What would give the fight away stays as it was.</summary>
        public void RenderShop(ClientState s) => _shop.Render(s, _ui.State);

        public void Render(ClientState s)
        {
            _ui.State = s;
            _shop.Render(s);
            _traits.Render();
            _champion.Render(s);
            _players.Render(s);
            _factions.Render(s);
            _favors.Render(s);
            _bag.Render(s);
            HideForOut();
            _ui.Tip.Refresh();
        }

        /// <summary>The card of a unit on the board while the pointer is on it. Null hides it, unless a click has pinned it.</summary>
        public void HoverUnit(UnitView unit)
        {
            if (_ui.Tip.Kept || _bag.Dragging) return;
            if (unit != null) PlaceDetail(OnRight(unit));
            if (unit == null || !_ui.Data.HasUnit(unit.UnitId)) Unpin();
            else Detail(() => unit == null ? null : UnitCard.Build(_ui, _ui.Data.Unit(unit.UnitId), unit.Star, live: unit));
        }

        /// <summary>A click on a unit keeps its card open, so its traits can be pointed at; a click elsewhere closes it.</summary>
        public void ClickUnit(UnitView unit)
        {
            if (unit == null || !_ui.Data.HasUnit(unit.UnitId)) { Unpin(); return; }
            var def = _ui.Data.Unit(unit.UnitId);
            int star = unit.Star;
            Pin(() => UnitCard.Build(_ui, def, star, live: unit != null ? unit : null), OnRight(unit));
        }

        /// <summary>Keeps an item's card open with all it can become; a click on one of those shows that.</summary>
        public void InspectItem(string id)
        {
            var item = Explain.FindItem(_ui.Data, id);
            if (item == null || _game.style.display != DisplayStyle.Flex) return;
            Pin(() => ItemCard.Build(_ui, item), false);
        }

        private static bool OnRight(UnitView unit) => Camera.main != null && Camera.main.WorldToScreenPoint(unit.transform.position).x > Screen.width * 0.5f;

        /// <summary>Keeps a player's card open beside the scoreboard; while planning, their units take the place of the player's own.</summary>
        public void PinPlayer(int seat)
        {
            var p = _ui.State?.Player(seat);
            if (p != null && p.Alive && _ui.Campaign == null)
            {
                if (seat == _ui.State.Seat) { if (_visit >= 0) Visit(-1); }
                else if (seat != _visit) Visit(seat);
            }
            if (_phase != "combat") Pin(() => PlayerCard.Build(_ui, seat), false);
        }

        /// <summary>The player is knocked out and only watches.</summary>
        private bool Out => _ui.State != null && !_ui.State.Alive && _ui.Campaign == null && _phase != "patron_pick";

        /// <summary>Goes to another player's board or fight; -1 = back to one's own.</summary>
        public void Visit(int seat)
        {
            Unpin();
            OnScout?.Invoke(seat);
        }

        public void VisitNext(int step)
        {
            var s = _ui.State;
            if (s == null) return;
            var seats = s.Players.Where(p => p.Alive && p.Seat != s.Seat).Select(p => p.Seat).OrderBy(x => x).ToList();
            if (seats.Count == 0) return;
            int at = seats.IndexOf(_visit);
            PinPlayer(seats[at < 0 ? 0 : (at + step + seats.Count) % seats.Count]);
        }

        /// <summary>Shows whose board this is. -1 = the player's own.</summary>
        public void SetVisit(int seat)
        {
            _visit = _players.Visiting = seat;
            _fight.Watching = seat >= 0;
            var p = seat < 0 ? null : _ui.State?.Player(seat);
            _scout.style.display = p != null || Out ? DisplayStyle.Flex : DisplayStyle.None;
            _scoutName.text = p == null ? "" : _phase == "combat" ? p.Name + "'s fight" : p.Name + "'s board";
            _scoutBack.text = Out ? "Leave the game" : _phase == "combat" ? "Back to my fight" : "Back to my board";
            if (_ui.State != null) _players.Render(_ui.State);
        }

        /// <summary>Who fights whom; seats of -1 = nobody to show (monsters, or no fight).</summary>
        public void SetVersus(int seat, int foe)
        {
            _players.Foe = foe;
            if (foe < 0) _versus.Hide(); else _versus.Show(seat, foe);
            if (_ui.State != null) _players.Render(_ui.State);
        }

        /// <summary>Knocked out while others play on: watch them, or leave.</summary>
        public void ShowOut(int placement, int points, Action watch, Action leave)
        {
            var d = new Dialog("You finished " + PlayerCard.Ordinal(placement), 620, titleSize: 64);
            var t = Skin.Paragraph(d.Body, $"You are out of the game and earned {points} points. You can stay and watch the others, and leave at any time.", Skin.White);
            t.style.unityTextAlign = TextAnchor.MiddleCenter;
            d.Action("Watch the others", () => { Close(); watch(); }, 270);
            d.Action("Leave the game", leave, 270);
            Show(d);
        }

        private void HideForOut()
        {
            if (!Out) { _side.style.display = DisplayStyle.Flex; return; }
            foreach (var e in new[] { _side, _shop.Root, _bag.Root }) e.style.display = DisplayStyle.None;
        }

        /// <summary>What the player got from a monster round, in the middle of the screen for a few seconds.</summary>
        /// <param name="slain">The boss was beaten, which pays more.</param>
        /// <param name="choice">There is also an item to choose when planning begins.</param>
        public void ShowLoot(int gold, List<string> units, List<string> items, bool slain = false, bool choice = false)
        {
            if (gold <= 0 && units.Count == 0 && items.Count == 0) return;
            _loot.Clear();
            Skin.Text(_loot, slain ? "Boss slain! You found" : "You found", Skin.Head, Skin.Orange, "b12").style.marginBottom = 8;
            var row = Skin.Row(_loot, Justify.Center);
            foreach (var i in items) Thing(ItemTile.Build(_ui, null, i, 84, card: false), Explain.FindItem(_ui.Data, i)?.Name);
            foreach (var unit in units) if (_ui.Data.HasUnit(unit)) Thing(_ui.UnitTile(null, unit, 84, 1, card: false), _ui.Data.Unit(unit).Name);
            if (gold > 0) Thing(Skin.Icon(null, Glyphs.Icon("coin", Ui.Gold), 84), gold + " gold");
            if (choice) Skin.Text(_loot, "and an item to choose", Skin.Body, Skin.Yellow, "b12").style.marginTop = 8;
            foreach (var e in _loot.Query().ToList()) e.pickingMode = PickingMode.Ignore;
            _loot.style.display = DisplayStyle.Flex;
            Motion.Appear(_loot, 0, 24, 0.2f);
            _lootUntil = Time.time + 5f;

            void Thing(VisualElement picture, string name)
            {
                var col = Skin.Column(row);
                col.style.alignItems = Align.Center;
                col.style.width = 200;
                Motion.Appear(col, 0, 40, 0.3f, 0.15f + 0.14f * row.childCount);
                picture.style.marginRight = 0;
                col.Add(picture);
                Skin.Text(col, name ?? "", Skin.Body, Skin.White, "b12");
            }
        }

        /// <summary>Shows the tooltip of the first trait, as if pointed at (for the autopilot).</summary>
        public void TipFirstTrait()
        {
            var traits = _ui.MyTraits;
            if (traits.Count > 0) _ui.Tip.Show(_traits.Root.ElementAt(0), TraitCard.Build(_ui, traits[0].def));
        }

        /// <summary>The same for the first unit in the shop.</summary>
        public void TipFirstShop()
        {
            var id = _ui.State?.Shop.FirstOrDefault(x => x != null);
            if (id != null) _ui.Tip.Show(_shop.Root, UnitCard.Build(_ui, _ui.Data.Unit(id), 1));
        }

        /// <summary>Keeps a card open, beside the columns at the edges.</summary>
        private void Pin(Func<VisualElement> content, bool left)
        {
            Unpin();
            _ui.Tip.KeepAt(content, left ? 246 : -(_right.style.width.value.value + 18));
        }

        private void Detail(Func<VisualElement> content)
        {
            var card = content?.Invoke();
            if (card == null) { Unpin(); return; }
            _detailContent = content;
            _detailAge = 0;
            _detail.Clear();
            _detail.Add(card);
            Skin.Text(_detail, Tooltip.Hint, Skin.Body, Skin.Grey).style.marginTop = 6;
            foreach (var e in _detail.Query().ToList()) e.pickingMode = PickingMode.Ignore;
            if (_detail.style.display != DisplayStyle.Flex) Motion.Appear(_detail, 0, 8, 0.12f);
            _detail.style.display = DisplayStyle.Flex;
        }

        private void Unpin()
        {
            _ui.Tip.Drop();
            _detailContent = null;
            _detail.Clear();
            _detail.style.display = DisplayStyle.None;
        }

        public void SetSellMode(bool on, int value = 0)
        {
            _shop.SetSell(on, value);
            if (on) Unpin();
        }

        public void Toast(string text, float seconds = 2.5f)
        {
            if (_over) return; // the final table says it all
            if (_toast.style.display == DisplayStyle.None || _toast.text != text) Motion.Appear(_toast, 0, -14, 0.16f);
            _toast.text = text;
            _toast.style.top = _hint.style.display == DisplayStyle.Flex ? 210 : 124;
            _toast.style.display = DisplayStyle.Flex;
            _toast.BringToFront();
            _toastUntil = Time.time + seconds;
        }

        /// <summary>Stays on screen until cleared with null: the connection is being made again.</summary>
        public void SetLink(string text)
        {
            _link.text = text ?? "";
            _link.style.display = text == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (text != null) _link.BringToFront();
        }

        public void Banner(string text, Color color, float seconds = 2f)
        {
            _banner.text = text;
            _banner.style.color = color;
            _banner.style.display = DisplayStyle.Flex;
            Motion.Appear(_banner, 0, 0, 0.12f);
            Motion.Punch(_banner, 1.7f, 0.35f);
            _bannerUntil = Time.time + seconds;
        }

        private void Update()
        {
            if (_ui == null) return;
            if (_screenSize.x != Screen.width || _screenSize.y != Screen.height) Rescale();
            _round.Tick();
            _update.Tick();
            PlaceSocial();
            _fight.Tick();
            if (_offer != null) _offer.style.visibility = _story.Busy ? Visibility.Hidden : Visibility.Visible; // first the story
            if (_lootUntil > 0 && Time.time > _lootUntil) { _loot.style.display = DisplayStyle.None; _lootUntil = 0; }
            Keys();
            if (_toastUntil > 0 && Time.time > _toastUntil) { _toast.style.display = DisplayStyle.None; _toastUntil = 0; }
            if (_bannerUntil > 0 && Time.time > _bannerUntil) { _banner.style.display = DisplayStyle.None; _bannerUntil = 0; }
            // A card on a fighting unit follows its health.
            if (_detailContent != null && (_detailAge += Time.deltaTime) > 0.25f) Detail(_detailContent);
            if (_story.Busy && _dialog == null)
            {
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) _story.Next();
                else if (Input.GetKeyDown(KeyCode.Escape)) ShowPause();
                return;
            }
            if (!Input.GetKeyDown(KeyCode.Escape)) return;
            if (!_ui.Tip.Kept && _chatOpen && _dialog == null && _menu == null) { OpenChat(false); (_root.focusController?.focusedElement as VisualElement)?.Blur(); return; }
            if (_ui.Tip.Kept) _ui.Tip.Drop();
            else if (_dialog != null) _dialog.Back?.Invoke();
            else if (_menu == null) ShowPause();
        }

        /// <summary>The quick keys, with what they do, for the settings.</summary>
        public static readonly (string key, string what)[] KeyList =
        {
            ("D", "Reroll the shop"), ("F", "Buy XP"), ("L", "Lock the shop"), ("Space", "Ready"), ("Enter", "Chat"), ("Right click", "Keep a card open and look closer"),
            ("E", "Sell the unit under the pointer"), ("W", "Field or bench the unit under the pointer"), ("Esc", "Close what is open, or show the menu"),
        };

        /// <summary>The player is typing: the keys belong to the text.</summary>
        private bool Typing => _root.focusController?.focusedElement is VisualElement e && (e is TextField || e.GetFirstAncestorOfType<TextField>() != null);

        private void Keys()
        {
            if (Typing) return;
            if (_menu == null && _dialog == null && !_story.Busy && Input.GetKeyDown(KeyCode.Return) && _ui.Online?.Social != null)
            {
                OpenChat(true);
                _ui.Social.FocusChat();
                return;
            }
            foreach (var k in new[] { KeyCode.D, KeyCode.F, KeyCode.L, KeyCode.E, KeyCode.W, KeyCode.Space })
                if (Input.GetKeyDown(k)) { Press(k); return; }
        }

        public void Press(KeyCode k)
        {
            if (_phase != "planning" || _story.Busy || _menu != null || _dialog != null || _bag.Dragging || _ui.State == null) return;
            if (_offer != null && _offer.style.display != DisplayStyle.None) return;
            if (k == KeyCode.D) _shop.Press(OnReroll, reroll: true);
            else if (k == KeyCode.F) _shop.Press(OnBuyXp, reroll: false);
            else if (k == KeyCode.L) OnLock?.Invoke(!_shop.Locked);
            else if (k == KeyCode.E) OnSellHovered?.Invoke();
            else if (k == KeyCode.W) OnMoveHovered?.Invoke();
            else if (k == KeyCode.Space) OnReady?.Invoke();
        }

        // ---------------- picking (for drag and drop) ----------------

        /// <summary>A point of the panel in pixels of the screen, from the bottom left as Unity's input has it.</summary>
        public Vector2 ToScreen(Vector2 panel) => new Vector2(panel.x * _panel.scale, Screen.height - panel.y * _panel.scale);

        public Vector2 ToPanel(Vector2 screen) => new Vector2(screen.x / _panel.scale, (Screen.height - screen.y) / _panel.scale);

        private VisualElement Picked(Vector2 screen)
        {
            var panel = _root?.panel;
            return panel?.Pick(RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y)));
        }

        public ShopPanel Shop => _shop;
        public VisualElement TraitsRoot => _traits.Root;

        public bool IsOverUi(Vector2 screen)
        {
            var e = Picked(screen);
            return e != null && e != _root;
        }

        public bool IsOverShop(Vector2 screen)
        {
            for (var e = Picked(screen); e != null; e = e.parent)
                if (e == _shop.Root) return true;
            return false;
        }

        public static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
