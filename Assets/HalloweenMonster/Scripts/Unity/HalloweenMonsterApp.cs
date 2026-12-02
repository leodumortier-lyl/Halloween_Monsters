using System;
using System.Collections.Generic;
using System.Linq;
using HalloweenMonster.Core;
using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_2023_1_OR_NEWER
using UnityEngine.TextCore.Text;
#endif
#if HM_UGUI
using UnityEngine.EventSystems;
#endif
#if HM_INPUTSYSTEM && HM_UGUI
using UnityEngine.InputSystem.UI;
#endif

namespace HalloweenMonster.UnityUI
{
    /// <summary>
    /// Interface du jeu en UI Toolkit, construite en code + feuille de style
    /// Resources/HalloweenMonster/HalloweenMonster.uss. Démarre toute seule à l'appui sur Play.
    /// </summary>
    public class HalloweenMonsterApp : MonoBehaviour
    {
        static bool booted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { booted = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (booted) return;
            booted = true;
            var bg = new Color(0.78f, 0.76f, 0.71f);
            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;

            var go = new GameObject("Halloween Monster");
            go.SetActive(false);
            go.AddComponent<HalloweenMonsterApp>();
            DontDestroyOnLoad(go);
            go.SetActive(true);
        }

        enum View { Setup, Rules, Board, Handoff, Choose, Results, GameOver }

        static readonly string[] AllianceNames = { "—", "A", "B", "C", "D", "E" };

        // ---- État ----
        View view = View.Setup;
        View rulesReturn = View.Setup;
        GameEngine game;
        readonly GameConfig config = new GameConfig();

        int playerCount = 6;
        readonly List<string> names = new List<string>();
        readonly List<bool> isBot = new List<bool>();
        readonly List<int> alliance = new List<int>();
        string setupError;
        bool showHiddenHint;

        readonly Queue<int> pendingHumans = new Queue<int>();
        int currentPlayer = -1;
        WeaponType selWeapon;
        Target? selTarget, selTarget2;
        bool splitSwords, useOrderChange;
        int desiredPos = 1;
        int[] scouterHp;
        string chooseError;

        int trFrom = -1, trTo = -1, trAmount = 1;
        string trMessage;
        bool trError;
        readonly List<string> roundTransfers = new List<string>();
        int humansThisRound, humanIndex;

        // ---- UI ----
        UIDocument doc;
        VisualElement root, screenHost;
#if UNITY_2023_1_OR_NEWER
        FontAsset serifFont, sansFont;
#endif

        void Awake()
        {
            string[] defaults = { "Léo", "Eliandy", "Jules", "Daniel", "Citrouille", "Momie", "Spectre", "Goule", "Corbeau", "Vampire", "Gargouille" };
            for (int i = 0; i < 11; i++) { names.Add(defaults[i]); isBot.Add(i >= 1); alliance.Add(0); }

            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1280, 720);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            var theme = Resources.Load<ThemeStyleSheet>("HalloweenMonster/HalloweenMonsterTheme");
            if (theme != null) panel.themeStyleSheet = theme;

            EnsureEventSystem();

            // Le UIDocument vit sur un objet enfant activé après réglage du panel.
            var uiGo = new GameObject("UI");
            uiGo.SetActive(false);
            uiGo.transform.SetParent(transform, false);
            doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            uiGo.SetActive(true);
        }

        void OnEnable()
        {
            if (doc == null) return;
            root = doc.rootVisualElement;
            root.Clear();
            var sheet = Resources.Load<StyleSheet>("HalloweenMonster/HalloweenMonster");
            if (sheet != null) root.styleSheets.Add(sheet);
            else Debug.LogWarning("Halloween Monster : feuille de style introuvable dans Resources/HalloweenMonster.");
            root.AddToClassList("hm-root");
            LoadFonts();
#if UNITY_2023_1_OR_NEWER
            if (sansFont != null) root.style.unityFontDefinition = FontDefinition.FromSDFFont(sansFont);
#endif
            // Fond : mur de plâtre
            var bgLayer = new VisualElement(); bgLayer.AddToClassList("hm-layer");
            var stone = Tex("bg_stone");
            if (stone != null) { bgLayer.style.backgroundImage = new StyleBackground(stone); SetCover(bgLayer); }
            else bgLayer.style.backgroundColor = new Color(0.78f, 0.76f, 0.71f);
            root.Add(bgLayer);

            screenHost = new VisualElement(); screenHost.AddToClassList("hm-layer");
            root.Add(screenHost);
            Render();
        }

        static void EnsureEventSystem()
        {
#if HM_UGUI
            if (FindAnyEventSystem() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
#if HM_INPUTSYSTEM
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
            DontDestroyOnLoad(es);
#endif
        }

#if HM_UGUI
        static EventSystem FindAnyEventSystem()
        {
#if UNITY_2023_1_OR_NEWER
            return UnityEngine.Object.FindAnyObjectByType<EventSystem>();
#else
            return UnityEngine.Object.FindObjectOfType<EventSystem>();
#endif
        }
#endif

        void LoadFonts()
        {
#if UNITY_2023_1_OR_NEWER
            serifFont = TryFont(new[] { "Didot", "Bodoni 72", "Georgia", "Times New Roman" }, "Regular");
            sansFont = TryFont(new[] { "Avenir Next", "Avenir", "Helvetica Neue", "Segoe UI", "Arial" }, "Regular");
#endif
        }

#if UNITY_2023_1_OR_NEWER
        static FontAsset TryFont(string[] families, string style)
        {
            foreach (var f in families)
            {
                try
                {
                    var fa = FontAsset.CreateFontAsset(f, style, 90);
                    if (fa != null) return fa;
                }
                catch (Exception) { }
            }
            return null;
        }
#endif

        readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();

        Texture2D Tex(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (!textures.TryGetValue(name, out var t))
            {
                t = Resources.Load<Texture2D>("HalloweenMonster/Art/" + name);
                textures[name] = t;
            }
            return t;
        }

        static void SetCover(VisualElement e)
        {
#if UNITY_2022_2_OR_NEWER
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
#else
            e.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
#endif
        }

        static void SetStretch(VisualElement e)
        {
#if UNITY_2022_2_OR_NEWER
            e.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
#else
            e.style.unityBackgroundScaleMode = ScaleMode.StretchToFill;
#endif
        }

        VisualElement Img(string texName, string classes)
        {
            var e = El(classes);
            var t = Tex(texName);
            if (t != null) e.style.backgroundImage = new StyleBackground(t);
#if UNITY_2022_2_OR_NEWER
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
#else
            e.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
#endif
            e.pickingMode = PickingMode.Ignore;
            return e;
        }

        static string WeaponIcon(WeaponType w)
        {
            switch (w)
            {
                case WeaponType.Poison: return "icon_poison";
                case WeaponType.Ice: return "icon_ice";
                case WeaponType.DualSwords: return "icon_swords";
                case WeaponType.Grenade: return "icon_grenade";
                case WeaponType.Dynamite: return "icon_dynamite";
                default: return "icon_dagger";
            }
        }

        // =====================================================================
        //  Helpers de construction
        // =====================================================================
        static VisualElement El(string classes, params VisualElement[] children)
        {
            var e = new VisualElement();
            AddClasses(e, classes);
            foreach (var c in children) if (c != null) e.Add(c);
            return e;
        }

        static void AddClasses(VisualElement e, string classes)
        {
            if (string.IsNullOrEmpty(classes)) return;
            foreach (var c in classes.Split(' ')) if (c.Length > 0) e.AddToClassList(c);
        }

        static Label L(string text, string classes = null)
        {
            var l = new Label(text);
            AddClasses(l, classes);
            return l;
        }

        Label Serif(string text, string classes = null)
        {
            var l = L(text, classes);
            l.AddToClassList("serif");
#if UNITY_2023_1_OR_NEWER
            if (serifFont != null) l.style.unityFontDefinition = FontDefinition.FromSDFFont(serifFont);
#endif
            return l;
        }

        static Button B(string text, Action onClick, string classes = "btn")
        {
            var b = new Button(onClick) { text = text };
            AddClasses(b, classes);
            return b;
        }

        static VisualElement Panel(string title, string classes = null)
        {
            var p = El("panel " + (classes ?? ""));
            if (!string.IsNullOrEmpty(title)) p.Add(L(title.ToUpperInvariant(), "plate panel__title"));
            return p;
        }

        VisualElement Stepper(string label, int value, Action<int> set, int min, int max)
        {
            return El("stepper",
                L(label, "stepper__label"),
                B("–", () => { set(Mathf.Max(min, value - 1)); Render(); }, "btn btn--icon"),
                Serif(value.ToString(), "stepper__value"),
                B("+", () => { set(Mathf.Min(max, value + 1)); Render(); }, "btn btn--icon"));
        }

        VisualElement Switch(string label, bool value, Action<bool> set)
        {
            var track = El("switch__track", El("switch__knob"));
            var sw = El("switch" + (value ? " switch--on" : ""), track, L(label));
            sw.RegisterCallback<ClickEvent>(_ => { set(!value); Render(); });
            return sw;
        }

        static Label Badge(PlayerState p)
        {
            if (p.AllianceId < 0) return null;
            string letter = AllianceNames[p.AllianceId + 1];
            return L(letter, "badge badge--" + letter.ToLowerInvariant());
        }

        VisualElement Ornament()
        {
            return El("ornament", El("ornament__line"), El("ornament__diamond"), El("ornament__line"));
        }

        // =====================================================================
        //  Rendu
        // =====================================================================
        void Render()
        {
            if (screenHost == null) return;
            screenHost.Clear();
            VisualElement s;
            switch (view)
            {
                case View.Setup: s = BuildSetup(); break;
                case View.Rules: s = BuildRules(); break;
                case View.Board: s = BuildBoardScreen(); break;
                case View.Handoff: s = BuildHandoff(); break;
                case View.Choose: s = BuildChoose(); break;
                case View.Results: s = BuildResults(); break;
                default: s = BuildGameOver(); break;
            }
            s.AddToClassList("hm-screen");
            screenHost.Add(s);
        }

        void Go(View v)
        {
            bool changed = v != view;
            view = v;
            Render();
            if (changed && screenHost.childCount > 0)
            {
                var s = screenHost[0];
                s.AddToClassList("hm-screen--enter");
                s.schedule.Execute(() => s.RemoveFromClassList("hm-screen--enter")).ExecuteLater(16);
            }
        }

        VisualElement TopBar(string title, string subtitle = null)
        {
            var center = El("topbar__center", L("MAIN MATCH", "ribbon"), Serif(title, "topbar__title"));
            var left = El("topbar__left");
            if (!string.IsNullOrEmpty(subtitle)) left.Add(L(subtitle.ToUpperInvariant(), "plate"));
            return El("topbar", left, center,
                El("topbar__right", B("Règles", () => { rulesReturn = view; Go(View.Rules); }, "btn btn--small btn--ghost")));
        }

        // ---------------------------------------------------------------- Setup
        VisualElement BuildSetup()
        {
            var s = El("setup");
            s.Add(L("MAIN MATCH", "ribbon"));
            s.Add(Serif("Halloween Monster", "h1"));
            s.Add(L("d'après The Devil's Plan — saison 2", "setup__subtitle"));
            var parade = El("setup__monsters");
            foreach (var d in MonsterRoster.Create()) parade.Add(Img(d.Art, "setup__monster"));
            s.Add(parade);

            var players = Panel("Joueurs", "setup__players");
            players.Add(Stepper("Nombre de joueurs", playerCount, v => playerCount = v, 3, 11));
            players.Add(El("rule"));
            var head = El("player-head", L("", "player-row__idx"), L("NOM", "player-head__name"), L("CONTRÔLE", "player-head__ctrl"), L("ALLIANCE", "player-head__all"));
            players.Add(head);
            var list = new ScrollView(ScrollViewMode.Vertical);
            for (int i = 0; i < playerCount; i++)
            {
                int idx = i;
                var field = new TextField { value = names[i], maxLength = 18 };
                field.AddToClassList("player-row__name");
                field.RegisterValueChangedCallback(e => names[idx] = e.newValue);

                var ctrl = El("player-row__group player-row__ctrl",
                    B("Humain", () => { isBot[idx] = false; Render(); }, "pill" + (isBot[idx] ? "" : " pill--on")),
                    B("Bot", () => { isBot[idx] = true; Render(); }, "pill" + (isBot[idx] ? " pill--on" : "")));

                var all = El("player-row__group");
                for (int a = 0; a < AllianceNames.Length; a++)
                {
                    int aa = a;
                    var pill = B(AllianceNames[a], () => { alliance[idx] = aa; Render(); }, "pill" + (alliance[idx] == a ? " pill--on" : ""));
                    pill.tooltip = a == 0 ? "Sans alliance" : "Alliance " + AllianceNames[a];
                    if (a > 0 && alliance[idx] == a) pill.AddToClassList("pill--" + AllianceNames[a].ToLowerInvariant());
                    all.Add(pill);
                }
                list.Add(El("player-row", L((i + 1).ToString("00"), "player-row__idx"), field, ctrl, all));
            }
            players.Add(list);

            // Légende + composition des alliances
            var legend = El("legend");
            legend.Add(L("ALLIANCE", "legend__title"));
            legend.Add(El("legend__item", L("—", "pill legend__pill"), L("sans alliance", "legend__text")));
            legend.Add(El("legend__item", L("A … E", "pill legend__pill"), L("même lettre = alliés · 3 joueurs max · définitive · PV échangeables · score final = moyenne de l'alliance", "legend__text grow")));
            players.Add(El("rule"));
            players.Add(legend);
            var groups = El("legend__groups");
            for (int a = 1; a < AllianceNames.Length; a++)
            {
                var members = new List<string>();
                for (int i = 0; i < playerCount; i++) if (alliance[i] == a) members.Add(string.IsNullOrWhiteSpace(names[i]) ? "Joueur " + (i + 1) : names[i].Trim());
                if (members.Count == 0) continue;
                string letter = AllianceNames[a];
                string status = members.Count == 1 ? "  (seul : ignorée)" : members.Count > 3 ? "  (trop de membres !)" : "  (" + members.Count + "/3)";
                groups.Add(El("legend__group",
                    L(letter, "badge badge--" + letter.ToLowerInvariant()),
                    L(string.Join(", ", members) + status, members.Count > 3 ? "legend__text red" : members.Count == 1 ? "legend__text faint" : "legend__text")));
            }
            if (groups.childCount == 0) groups.Add(L("Aucune alliance pour l'instant : tout le monde joue en solo.", "legend__text faint"));
            players.Add(groups);

            var opts = Panel("Options", "setup__options");
            opts.Add(Stepper("Pieces de départ", config.StartingPieces, v => config.StartingPieces = v, 0, 5));
            opts.Add(Stepper("Rounds maximum", config.MaxRounds, v => config.MaxRounds = v, 3, 15));
            opts.Add(Stepper("Niveau des bots", config.BotSkill, v => config.BotSkill = v, 0, 2));
            opts.Add(El("rule"));
            opts.Add(Switch("Règle cachée de l'épisode", config.HiddenRuleEnabled, v => config.HiddenRuleEnabled = v));
            if (config.HiddenRuleEnabled)
            {
                opts.Add(Switch("Les bots la connaissent", config.BotsUseHiddenRule, v => config.BotsUseHiddenRule = v));
                opts.Add(Switch("L'indiquer à l'écran (spoiler)", showHiddenHint, v => showHiddenHint = v));
            }
            opts.Add(El("rule"));
            opts.Add(L("Alliances : 3 joueurs maximum, définitives pour toute la partie.", "small muted"));
            if (!string.IsNullOrEmpty(setupError)) opts.Add(L(setupError, "error"));

            s.Add(El("setup__body", players, opts));
            s.Add(El("setup__actions",
                B("Règles", () => { rulesReturn = View.Setup; Go(View.Rules); }),
                B("LANCER LA PARTIE", StartGame, "btn btn--primary")));
            return s;
        }

        void StartGame()
        {
            setupError = null;
            for (int a = 1; a < AllianceNames.Length; a++)
            {
                int count = 0;
                for (int i = 0; i < playerCount; i++) if (alliance[i] == a) count++;
                if (count > config.MaxAllianceSize) { setupError = "L'alliance " + AllianceNames[a] + " compte plus de 3 membres."; Render(); return; }
            }
            var list = new List<(string, bool, int)>();
            for (int i = 0; i < playerCount; i++)
            {
                string n = string.IsNullOrWhiteSpace(names[i]) ? "Joueur " + (i + 1) : names[i].Trim();
                list.Add((n, isBot[i], alliance[i] - 1));
            }
            config.Seed = -1;
            game = new GameEngine(config, list);
            ResetTransferUI();
            Go(View.Board);
        }

        // ---------------------------------------------------------------- Règles
        VisualElement BuildRules()
        {
            var s = El("col grow");
            s.Add(TopBar("Règles du jeu"));
            var p = Panel(null, "rules");
            var sv = new ScrollView(ScrollViewMode.Vertical);
            void Section(string head, params string[] lines)
            {
                var sec = El("rules__section", L(head, "plate rules__head"));
                foreach (var l in lines) sec.Add(L(l, "rules__text"));
                sv.Add(sec);
            }
            Section("BUT", "Vaincre des monstres pour gagner des points de victoire (PV) et du butin. Chaque joueur commence avec 5 PV et une Dague (3 dégâts, réutilisable).");
            Section("MONSTRES", "Le cœur d'un monstre indique à la fois ses points de vie et les PV qu'il rapporte. Celui qui porte le coup final remporte ses PV et tout son butin : armes spéciales et Pieces.", "Un monstre vaincu est aussitôt remplacé par le premier de la file d'attente.");
            Section("DÉROULEMENT D'UN ROUND",
                "1 · Transferts — les membres d'une alliance peuvent s'échanger des PV. Chacun garde au moins 1 PV.",
                "2 · Choix secret — chacun choisit une cible et une arme, à l'abri des regards. Attaquer est obligatoire.",
                "3 · Résolution — dans l'ordre du tour, du plus grand nombre de PV au plus petit. En cas d'égalité : tirage au sort, puis ordre inversé au round suivant.");
            Section("ATTAQUES",
                "Une attaque ne rate jamais : si le monstre visé est déjà tombé, elle frappe celui qui l'a remplacé.",
                "Les dégâts en trop sont perdus. Les PV restants des monstres sont secrets. Seuls les noms des vainqueurs sont annoncés.");
            Section("ARMES SPÉCIALES — USAGE UNIQUE",
                "Poison : 1 dégât, puis 1 à chacun de tes tours suivants.   Glace : 3 dégâts, la cible est gelée pour les autres jusqu'à ton prochain tour.",
                "Doubles épées : 4 dégâts, ou 2 + 2 sur deux cibles.   Grenade : 6 dégâts.   Dynamite : 10 dégâts, à ton tour du round suivant.");
            Section("OBJETS — 1 PIECE",
                "Scouter : voir les PV restants des monstres.   Changement d'ordre : choisir ta position pour ce round.");
            Section("ALLIANCES ET FIN DE PARTIE",
                "Alliances de 3 joueurs maximum, définitives. Le score final d'un membre est la moyenne de son alliance.",
                "La partie s'arrête quand tous les monstres sont vaincus (ou au round maximum). Le meilleur score remporte 6 Pieces, partagées en cas d'égalité.");
            Section("UN DERNIER CONSEIL", "Les cibles valides sont encadrées d'une double ligne. Lis attentivement… et observe.");
            p.Add(sv);
            s.Add(p);
            s.Add(El("setup__actions", B("RETOUR", () => Go(rulesReturn), "btn btn--primary")));
            return s;
        }

        // ---------------------------------------------------------------- Plateau
        VisualElement BuildBoardArea(bool interactive, int[] knownHp)
        {
            var area = El("col");
            var arena = El("arena");

            var field = El("field");
            for (int i = 0; i < game.Battlefield.Length; i++)
            {
                var slot = El("mslot",
                    El("diamond", El("diamond__shape"), L((i + 1).ToString(), "diamond__num")),
                    MonsterCard(game.Battlefield[i], i, false, interactive, knownHp));
                field.Add(slot);
            }
            arena.Add(field);

            var qz = El("queue-zone", L("FILE D'ATTENTE", "plate"));
            var queue = El("queue");
            const int shown = 5;
            for (int i = 0; i < game.Queue.Count && i < shown; i++) queue.Add(MonsterCard(game.Queue[i], -1, true, false, null));
            if (game.Queue.Count > shown) queue.Add(L("+" + (game.Queue.Count - shown), "queue__more"));
            if (game.Queue.Count == 0) queue.Add(L("La file est vide.", "muted"));
            qz.Add(queue);
            arena.Add(qz);
            area.Add(arena);

            var order = El("order", L("ORDRE DU TOUR", "plate order__label"));
            var strip = El("order__strip");
            for (int i = 0; i < game.TurnOrder.Count; i++) strip.Add(OrderChip(i + 1, interactive));
            order.Add(strip);
            if (showHiddenHint && game.Config.HiddenRuleEnabled && game.TurnOrder.Any(id => HiddenRule.IsFramedPosition(game, game.Get(id).OrderPosition)))
                area.Add(L("Les positions encadrées d'une double ligne sont attaquables comme des monstres : leurs PV servent de points de vie. À 0, le joueur est éliminé et son attaquant récupère ses PV, ses Pieces et ses armes.", "hidden-hint"));
            area.Add(order);
            return area;
        }

        VisualElement MonsterCard(MonsterState m, int slot, bool small, bool interactive, int[] knownHp)
        {
            var card = El("mcard" + (small ? " mcard--small" : ""));
            if (m == null)
            {
                card.AddToClassList("mcard--empty");
                card.Add(El("spacer"));
                card.Add(L("Champ vide", "center muted"));
                card.Add(El("spacer"));
                return card;
            }

            var band = El("mcard__band", Img("icon_heart", "mcard__heart"), Serif(m.Def.Hp.ToString(), "mcard__hpnum"));
            var bandTex = Tex("band_silver");
            if (bandTex != null) { band.style.backgroundImage = new StyleBackground(bandTex); SetStretch(band); }
            if (knownHp != null && slot >= 0 && knownHp[slot] >= 0) band.Add(L("RESTE " + knownHp[slot], "mcard__left"));
            card.Add(band);

            var art = El("mcard__art");
            var paper = Tex("paper_grid");
            if (paper != null) { art.style.backgroundImage = new StyleBackground(paper); SetCover(art); }
            foreach (var c in new[] { "tl", "tr", "bl", "br" }) art.Add(Img("icon_corner", "corner corner--" + c));
            art.Add(Img(m.Def.Art, "mcard__img"));
            art.Add(L(m.Def.Name, "mcard__name"));
            card.Add(art);

            var loot = El("mcard__loot");
            foreach (var w in m.Def.LootWeapons) loot.Add(Img(WeaponIcon(w), "loot-icon"));
            for (int k = 0; k < m.Def.LootPieces; k++) loot.Add(Img("icon_piece", "loot-icon"));
            card.Add(loot);

            if (slot >= 0)
            {
                var t = Target.Field(slot);
                if (IsSelected(t)) card.AddToClassList("mcard--selected");
                if (interactive)
                {
                    card.AddToClassList("mcard--selectable");
                    card.RegisterCallback<ClickEvent>(_ => OnTargetClicked(t));
                }
            }
            if (!small) { var df = El("dframe"); df.pickingMode = PickingMode.Ignore; card.Add(df); }
            card.tooltip = m.Def.Name + " — " + m.Def.Hp + " PV — butin : " + m.Def.LootLabel();
            return card;
        }

        VisualElement OrderChip(int pos, bool interactive)
        {
            var p = game.PlayerAtPosition(pos);
            var t = Target.Order(pos);
            bool framed = HiddenRule.IsFramedPosition(game, pos);
            var inner = El("ochip__inner");
            var chip = El("ochip", inner);
            if (framed)
            {
                chip.AddToClassList("ochip--framed");
                var df = El("dframe"); df.pickingMode = PickingMode.Ignore; chip.Add(df);
            }
            if (view == View.Choose && p.Id == currentPlayer) chip.AddToClassList("ochip--me");
            if (IsSelected(t)) chip.AddToClassList("ochip--selected");
            if (!p.Alive) chip.AddToClassList("ochip--dead");

            var top = El("ochip__top", L(pos.ToString(), "ochip__pos"), L(p.Name, "ochip__name"));
            var bottom = El("ochip__bottom", Serif(p.VP.ToString(), "ochip__vp"), L("PV", "ochip__unit"), El("spacer"));
            var badge = Badge(p); if (badge != null) bottom.Add(badge);
            if (p.IsBot) bottom.Add(L("BOT", "badge badge--bot"));
            inner.Add(top);
            inner.Add(bottom);

            if (interactive && framed)
            {
                chip.AddToClassList("ochip--selectable");
                chip.RegisterCallback<ClickEvent>(_ => OnTargetClicked(t));
            }
            return chip;
        }

        bool IsSelected(Target t)
        {
            if (view != View.Choose) return false;
            return (selTarget.HasValue && selTarget.Value.Same(t)) || (selTarget2.HasValue && selTarget2.Value.Same(t));
        }

        /// <summary>Bandeau « qui joue / quelle phase » affiché sous l'en-tête pendant la partie.</summary>
        VisualElement StatusBar()
        {
            int step = view == View.Board ? 0 : (view == View.Handoff || view == View.Choose) ? 1 : 2;
            string[] steps = { "1  Transferts", "2  Choix secrets", "3  Résolution" };
            var bar = El("status");
            bar.Add(L("ROUND " + game.Round + " / " + game.Config.MaxRounds, "plate status__round"));
            for (int i = 0; i < steps.Length; i++)
                bar.Add(L(steps[i], "status__step" + (i == step ? " status__step--on" : i < step ? " status__step--done" : "")));

            string now;
            if (view == View.Board)
                now = "Tous les joueurs · les alliés peuvent s'échanger des PV";
            else if (view == View.Handoff || view == View.Choose)
            {
                var p = game.Get(currentPlayer);
                var rest = pendingHumans.Select(id => game.Get(id).Name).ToList();
                now = "Au tour de " + p.Name + "  (" + humanIndex + " / " + humansThisRound + ")";
                now += rest.Count > 0 ? "  ·  ensuite : " + string.Join(", ", rest) : "  ·  dernier joueur";
                if (game.Alive().Any(x => x.IsBot)) now += "  ·  les bots ont déjà choisi";
            }
            else now = "Résultats du round " + game.Round;
            bar.Add(El("spacer"));
            bar.Add(L("EN COURS", "status__label"));
            bar.Add(Serif(now, "status__now"));
            return bar;
        }

        VisualElement BuildBoardScreen()
        {
            var s = El("col grow");
            s.Add(TopBar("Halloween Monster", "Phase de transferts"));
            s.Add(StatusBar());
            s.Add(BuildBoardArea(false, null));

            var dock = El("dock");
            dock.Add(BuildTransferPanel());
            var side = Panel("Transferts du round", "dock__side");
            if (roundTransfers.Count == 0) side.Add(L("Aucun transfert pour l'instant.", "small muted"));
            foreach (var t in roundTransfers) side.Add(L(t, "small"));
            side.Add(El("spacer"));
            side.Add(B("TERMINER → CHOIX DES ARMES", BeginChoosing, "btn btn--primary"));
            dock.Add(side);
            s.Add(dock);
            return s;
        }

        VisualElement BuildTransferPanel()
        {
            var p = Panel("Transfert de PV entre alliés", "dock__main");
            var groups = game.Alive().Where(x => x.AllianceId >= 0).GroupBy(x => x.AllianceId).Where(g => g.Count() >= 2).ToList();
            if (groups.Count == 0)
            {
                p.Add(L("Aucune alliance active : il n'y a rien à transférer. Passez directement au choix des armes.", "muted"));
                return p;
            }
            var members = groups.SelectMany(g => g).ToList();
            if (trFrom < 0 || !members.Any(m => m.Id == trFrom)) trFrom = members[0].Id;
            var from = game.Get(trFrom);
            var mates = game.AllianceMembers(from.AllianceId).Where(m => m.Id != trFrom).ToList();
            if (trTo < 0 || !mates.Any(m => m.Id == trTo)) trTo = mates[0].Id;
            var to = game.Get(trTo);
            int max = Mathf.Max(0, from.VP - 1);
            trAmount = Mathf.Clamp(trAmount, 1, Mathf.Max(1, max));

            VisualElement PersonPill(PlayerState m, bool on, Action click)
            {
                var b = B("", click, "pill tr-pill" + (on ? " pill--on" : ""));
                var badge = Badge(m); if (badge != null) b.Add(badge);
                b.Add(L(m.Name, "tr-pill__name"));
                b.Add(L(m.VP + " PV", "tr-pill__vp"));
                return b;
            }

            var giveRow = El("tr-row", L("QUI DONNE ?", "tr-label"));
            foreach (var m in members) { var mm = m; giveRow.Add(PersonPill(m, m.Id == trFrom, () => { trFrom = mm.Id; trTo = -1; trMessage = null; Render(); })); }
            p.Add(giveRow);

            var toRow = El("tr-row", L("À QUI ?", "tr-label"));
            foreach (var m in mates) { var mm = m; toRow.Add(PersonPill(m, m.Id == trTo, () => { trTo = mm.Id; trMessage = null; Render(); })); }
            p.Add(toRow);

            var amtVal = Serif(trAmount + " PV", "h3 center"); amtVal.style.width = 70;
            var minus = B("–", () => { trAmount = Mathf.Max(1, trAmount - 1); Render(); }, "btn btn--icon");
            var plus = B("+", () => { trAmount = Mathf.Min(max, trAmount + 1); Render(); }, "btn btn--icon");
            minus.SetEnabled(trAmount > 1); plus.SetEnabled(trAmount < max);
            p.Add(El("tr-row", L("COMBIEN ?", "tr-label"), minus, amtVal, plus, L("max " + max + " (il faut garder 1 PV)", "small muted")));

            var recap = El("tr-recap");
            if (max < 1)
                recap.Add(L(from.Name + " n'a que 1 PV : il ne peut rien donner.", "red grow"));
            else
            {
                recap.Add(Serif(from.Name + " donne " + trAmount + " PV à " + to.Name, "tr-recap__main"));
                recap.Add(L("après : " + from.Name + " " + (from.VP - trAmount) + " PV · " + to.Name + " " + (to.VP + trAmount) + " PV", "small muted tr-recap__after"));
                recap.Add(El("spacer"));
                recap.Add(B("VALIDER", () =>
                {
                    string err = game.TransferVP(trFrom, trTo, trAmount);
                    trError = err != null;
                    if (err == null)
                    {
                        roundTransfers.Add(from.Name + " → " + to.Name + " : " + trAmount + " PV");
                        trMessage = "Fait : " + from.Name + " a donné " + trAmount + " PV à " + to.Name + ".";
                        trAmount = 1;
                    }
                    else trMessage = err;
                    Render();
                }, "btn btn--small btn--primary"));
            }
            p.Add(recap);
            if (!string.IsNullOrEmpty(trMessage)) p.Add(L(trMessage, trError ? "small red" : "small muted"));
            return p;
        }

        void ResetTransferUI() { trFrom = trTo = -1; trAmount = 1; trMessage = null; trError = false; roundTransfers.Clear(); }

        void BeginChoosing()
        {
            game.EndTransferPhase();
            pendingHumans.Clear();
            foreach (var p in game.Alive().Where(p => !p.IsBot)) pendingHumans.Enqueue(p.Id);
            humansThisRound = pendingHumans.Count;
            humanIndex = 0;
            NextHumanOrResolve();
        }

        void NextHumanOrResolve()
        {
            if (pendingHumans.Count > 0)
            {
                currentPlayer = pendingHumans.Dequeue();
                humanIndex++;
                Go(View.Handoff);
                return;
            }
            game.Resolve();
            selTarget = selTarget2 = null;
            currentPlayer = -1;
            Go(game.Phase == Phase.GameOver ? View.GameOver : View.Results);
        }

        // ---------------------------------------------------------------- Passage de l'appareil
        VisualElement BuildHandoff()
        {
            var p = game.Get(currentPlayer);
            var s = El("handoff grow");
            s.Add(L("ROUND " + game.Round + "  ·  CHOIX SECRET", "ribbon"));
            s.Add(Ornament());
            s.Add(L("Passe l'appareil à", "muted"));
            s.Add(Serif(p.Name, "handoff__name"));
            s.Add(L("Les autres joueurs détournent le regard.", "handoff__hint"));
            var rest = pendingHumans.Select(id => game.Get(id).Name).ToList();
            s.Add(L("Joueur " + humanIndex + " sur " + humansThisRound + (rest.Count > 0 ? "  ·  ensuite : " + string.Join(", ", rest) : "  ·  dernier à choisir"), "handoff__progress"));
            s.Add(B("JE SUIS " + p.Name.ToUpperInvariant(), () =>
            {
                selWeapon = WeaponType.Dagger; selTarget = selTarget2 = null;
                splitSwords = useOrderChange = false; desiredPos = 1; scouterHp = null; chooseError = null;
                Go(View.Choose);
            }, "btn btn--primary"));
            return s;
        }

        // ---------------------------------------------------------------- Choix secret
        VisualElement BuildChoose()
        {
            var p = game.Get(currentPlayer);
            var s = El("col grow");
            s.Add(TopBar(p.Name, p.VP + " PV · " + p.Pieces + (p.Pieces > 1 ? " Pieces" : " Piece")));
            s.Add(StatusBar());
            s.Add(BuildBoardArea(true, scouterHp));

            var dock = El("dock");
            var weapons = Panel("Ton arme", "dock__main");
            var wrow = El("weapons");
            foreach (WeaponType wt in Enum.GetValues(typeof(WeaponType)))
            {
                int c = p.CountOf(wt);
                if (c == 0) continue;
                var w = wt;
                var card = El("wcard" + (selWeapon == wt ? " wcard--on" : ""),
                    Img(WeaponIcon(wt), "wcard__icon"),
                    El("col", L(WeaponInfo.Name(wt), "wcard__name"), Serif(wt == WeaponType.DualSwords ? "4" : WeaponInfo.Damage(wt).ToString(), "wcard__dmg")));
                if (wt != WeaponType.Dagger) card.Add(L("×" + c, "wcard__count"));
                card.RegisterCallback<ClickEvent>(_ =>
                {
                    selWeapon = w;
                    if (w != WeaponType.DualSwords) { splitSwords = false; selTarget2 = null; }
                    Render();
                });
                wrow.Add(card);
            }
            weapons.Add(wrow);
            weapons.Add(L(WeaponInfo.Description(selWeapon), "desc"));
            if (selWeapon == WeaponType.DualSwords)
                weapons.Add(Switch("Partager sur deux cibles (2 + 2)", splitSwords, v => { splitSwords = v; selTarget2 = null; }));
            string tgt = selTarget.HasValue ? selTarget.Value.Label() : "touche une cible encadrée sur le plateau";
            if (splitSwords) tgt += "   +   " + (selTarget2.HasValue ? selTarget2.Value.Label() : "deuxième cible ?");
            weapons.Add(El("row target-line", L("Cible :  ", "muted"), Serif(tgt, selTarget.HasValue ? "h3" : "muted")));
            dock.Add(weapons);

            var side = Panel("Objets · 1 Piece", "dock__side");
            var scout = B(scouterHp == null ? "Scouter : voir les PV" : "Scouter utilisé", () => { scouterHp = game.BuyScouter(p.Id); Render(); }, "btn btn--small");
            scout.SetEnabled(p.Pieces >= 1 && scouterHp == null);
            side.Add(scout);
            var oc = Switch("Changer d'ordre", useOrderChange, v => useOrderChange = v);
            oc.SetEnabled(p.Pieces >= 1 || useOrderChange);
            side.Add(oc);
            if (useOrderChange)
                side.Add(Stepper("Position voulue", desiredPos, v => desiredPos = v, 1, game.TurnOrder.Count));
            side.Add(El("spacer"));
            if (!string.IsNullOrEmpty(chooseError)) side.Add(L(chooseError, "error small"));
            side.Add(B("VALIDER L'ATTAQUE", () => ConfirmChoice(p), "btn btn--primary"));
            dock.Add(side);
            s.Add(dock);
            return s;
        }

        void OnTargetClicked(Target t)
        {
            if (splitSwords && selTarget.HasValue && !selTarget.Value.Same(t)) selTarget2 = t;
            else { selTarget = t; selTarget2 = null; }
            Render();
        }

        void ConfirmChoice(PlayerState p)
        {
            if (!selTarget.HasValue) { chooseError = "Choisis une cible."; Render(); return; }
            if (splitSwords && !selTarget2.HasValue) { chooseError = "Choisis la deuxième cible."; Render(); return; }
            var a = new PlayerAction
            {
                PlayerId = p.Id,
                Weapon = selWeapon,
                Target = selTarget.Value,
                SecondTarget = splitSwords ? selTarget2 : null,
                UseOrderChange = useOrderChange,
                DesiredPosition = desiredPos,
            };
            chooseError = game.SubmitAction(a);
            if (chooseError == null) NextHumanOrResolve(); else Render();
        }

        // ---------------------------------------------------------------- Résultats
        VisualElement BuildResults()
        {
            var s = El("col grow");
            s.Add(TopBar("Halloween Monster", "Résultats"));
            s.Add(StatusBar());
            s.Add(BuildBoardArea(false, null));
            var dock = El("dock");
            var ann = Panel("Annonces", "dock__main");
            var sv = new ScrollView(ScrollViewMode.Vertical);
            foreach (var line in game.PublicLog)
            {
                bool death = line.StartsWith("†");
                string icon = death ? "icon_dagger" : line.StartsWith("Aucun") ? "icon_corner" : "icon_heart";
                sv.Add(El("announce", Img(icon, "announce__icon"), L(line.TrimStart('†', ' '), death ? "grow red" : "grow")));
            }
            ann.Add(sv);
            dock.Add(ann);
            var side = Panel("Suite", "dock__side");
            side.Add(El("spacer"));
            side.Add(B("ROUND SUIVANT", () => { game.NextRound(); ResetTransferUI(); Go(View.Board); }, "btn btn--primary"));
            dock.Add(side);
            s.Add(dock);
            return s;
        }

        // ---------------------------------------------------------------- Fin
        VisualElement BuildGameOver()
        {
            var s = El("col grow");
            s.Add(TopBar("Fin de la partie"));
            var body = El("final");

            var rank = Panel("Classement", "final__ranking");
            int i = 0;
            foreach (var f in game.FinalScores)
            {
                i++;
                var r = El("rank" + (f.Winner ? " rank--winner" : "") + (f.Player.Alive ? "" : " rank--dead"),
                    Serif(f.Player.Alive ? i.ToString() : "†", "rank__pos"),
                    El("row grow", L(f.Player.Name, "rank__name"), Badge(f.Player)),
                    Serif(f.Player.Alive ? f.Score.ToString("0.#") + " PV" : "éliminé", "rank__score"),
                    L(f.Player.Pieces + " Pieces" + (f.RewardPieces > 0 ? " (+" + f.RewardPieces + ")" : ""), "rank__pieces"));
                rank.Add(r);
            }
            body.Add(rank);

            var log = Panel("Journal secret de la partie", "final__log");
            var sv = new ScrollView(ScrollViewMode.Vertical);
            foreach (var line in game.SecretLog) sv.Add(L(line, "log-line"));
            log.Add(sv);
            body.Add(log);
            s.Add(body);
            s.Add(El("setup__actions", B("NOUVELLE PARTIE", () => Go(View.Setup), "btn btn--primary")));
            return s;
        }
    }
}
