using TMPro;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine;
using UnityEngine.UI;
using Outpost.Player;
using Outpost.Enemy;
using Outpost.UI;
using static Outpost.UI.HudStyle;

namespace Outpost.Final
{
    internal sealed partial class SurvivalRun
    {
        static readonly Vector2 Mid = new Vector2(.5f,.5f);
        static readonly Color Ink = new Color(.018f,.028f,.044f,.96f);
        static readonly Color Slate = new Color(.08f,.11f,.14f,.93f);
        Canvas hud;
        Transform live, dashboard, cards, radioBar, medalBar, evac;
        TMP_Text offerTitle, armoryTag;
        TMP_Text subtitle, xp, objective, medalLabel, remaining, waypoint, rendezvous, status;
        TMP_Text metrics, plan, decisions, debugTitle, state;
        readonly TMP_Text[] perkTitle = new TMP_Text[3], perkDesc = new TMP_Text[3];
        readonly Image[] bars = new Image[4];
        float subtitleUntil, medalUntil, runTime;
        Vector3 cameraStart;
        Quaternion cameraRotation;

        static Transform Block(Transform p, string id, float x, float y, float w, float h, Color color)
            => Box(id,p,Mid,new Vector2(x,y),new Vector2(w,h),color).transform;

        static TMP_Text Label(Transform p, string content, float x, float y, float w, float h, int size,
            Color color, bool mono = false, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var t = Text(content.Length > 0 ? content : "Readout", p, size, align, Mid, new Vector2(x,y),new Vector2(w,h),mono);
            t.color = color;
            t.text = content;
            return t;
        }

        static void Fill(Transform node)
        {
            var rect = (RectTransform)node;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        VolumeProfile grade;
        void GradeScene()
        {
            var camera = motor.playerCamera;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.volumeLayerMask |= 1;
            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 90;
            grade = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = grade;
            var color = grade.Add<ColorAdjustments>();
            color.saturation.Override(-17f);
            color.postExposure.Override(FinalMode.SelectedMap == FinalMode.Map.Industrial ? -.78f : .08f);
            var edge = grade.Add<Vignette>();
            edge.intensity.Override(.27f);
            edge.smoothness.Override(.53f);
            if (FinalMode.SelectedMap == FinalMode.Map.Industrial)
                grade.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
        }

        void BuildHud()
        {
            GradeScene();
            var go = new GameObject("Survival HUD",typeof(Canvas),typeof(CanvasScaler));
            go.transform.SetParent(transform,false);
            hud = go.GetComponent<Canvas>();
            hud.renderMode = RenderMode.ScreenSpaceOverlay;
            hud.sortingOrder = 79;
            var scale = go.GetComponent<CanvasScaler>();
            scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(1920,1080);
            scale.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            live = Block(go.transform,"Survival",0,0,1,1,Color.clear);
            Fill(live);
            var tracker = Fade("Objectives",live,new Vector2(0,1),new Vector2(44,-368),new Vector2(398,112)).transform;
            tracker.localRotation = Quaternion.Euler(0,0,-1.15f);
            Block(tracker,"Signal",-158,55,82,3,Amber);
            xp = Label(tracker,"",-14,27,336,50,35,Ivory,false,Left);
            objective = Label(tracker,"",-14,-23,336,58,19,Ivory,true,Left);
            radioBar = Fade("Radio",live,Mid,new Vector2(0,-403),new Vector2(842,43)).transform;
            subtitle = Label(radioBar,"",0,0,730,42,22,Ivory);
            medalBar = Fade("Medal",live,Mid,new Vector2(0,121),new Vector2(526,50)).transform;
            Patch(medalBar,new Vector2(-172,0),58,Amber,8);
            medalLabel = Label(medalBar,"",31,0,342,46,25,Ivory);
            medalBar.gameObject.AddComponent<HudReveal>().offset = new Vector2(0,18);
            medalBar.gameObject.SetActive(false);
            waypoint = Label(Block(live,"Relay",0,0,272,44,Panel),"",0,0,266,58,19,Amber);
            rendezvous = Label(Block(live,"Exfil",0,0,272,44,Panel),"",0,0,266,58,19,Ally);
            armoryTag = Label(Block(live,"Armory",0,0,272,44,Panel),"",0,0,266,58,19,Amber);
            status = Label(live,"",0,-320,680,42,22,Ally);
            BuildCards();
            BuildDashboard();
        }

        readonly HudInsignia[] badges = new HudInsignia[3];
        Image countdown;
        void BuildCards()
        {
            cards = Block(live,"Field upgrades",0,-294,1090,164,Color.clear);
            var head = Block(cards,"Offer",0,70,1072,40,Ink);
            offerTitle = Label(head,"FIELD UPGRADE",-328,0,375,40,24,Ivory,false,Left);
            offerTitle.characterSpacing=6;
            remaining = Label(head,"",236,0,560,36,18,Amber,true,Right);
            countdown = Box("Countdown",head,new Vector2(0,0),Vector2.zero,new Vector2(1072,2),Amber);
            for(int i=0;i<3;i++)
            {
                bool primary=i==0;
                var card = Block(cards,"Choice",(i-1)*364,-20,344,118,primary?new Color(.164f,.073f,.026f,.97f):Ink);
                var entrance = card.gameObject.AddComponent<HudReveal>();
                entrance.delay=i*.045f;
                entrance.offset=new Vector2(0,-24);
                if(primary) Corners(card,Amber);
                Block(card,"Baseline",0,-58,344,2,primary?Amber:Rule);
                badges[i]=Patch(card,new Vector2(-121,0),76,primary?Amber:Ivory,0);
                var key = Block(card,"Hotkey",-59,21,32,32,primary?Amber:Ivory);
                if (primary) Glow(key);
                Label(key,(i+3).ToString(),0,0,30,34,23,GameMenu.Ink);
                perkTitle[i]=Label(card,"",62,21,194,42,25,primary?Amber:Ivory,false,Left);
                perkDesc[i]=Label(card,"",42,-19,234,54,20,Muted,false,Left);
                var font=GameMenu.Instance?.bodyFont;
                if(font!=null) perkDesc[i].font=font;
                perkDesc[i].enableAutoSizing=true;
                perkDesc[i].fontSizeMin=16;
                perkDesc[i].fontSizeMax=20;
            }
            cards.gameObject.SetActive(false);
        }
        static string PerkTitle(int i) => i < 6 ? Names[i] : i == 6 ? "TRAUMA KIT" : i == 7 ? "GRID PATCH" : "BOUNTY";
        void ShowCards()
        {
            offerTitle.text = "FIELD UPGRADE";
            for (int i=0;i<3;i++)
            {
                int id = (int)options[i];
                badges[i].SetSymbol(id);
                perkTitle[i].text = PerkTitle(id);
                perkDesc[i].text = id < 6 ? Details[id] : id == 6 ? "Heal 60 HP" : id == 7 ? "Repair 150 HP" : "+1,000 points";
            }
            cards.gameObject.SetActive(true);
            Draw();
        }

        void Marker(TMP_Text label, bool visible, Vector3 pos, string text, string key, float progress)
        {
            var plate = (RectTransform)label.transform.parent;
            plate.gameObject.SetActive(visible);
            if (!visible) return;
            var cam = motor.playerCamera;
            float dist = Vector3.Distance(player.transform.position,pos);
            var uv = cam.WorldToViewportPoint(pos + Vector3.up * 1.4f);
            var size = ((RectTransform)live).rect.size;
            var delta = Vector2.Scale(new Vector2(uv.x-.5f,uv.y-.5f),size);
            if (uv.z <= 0) delta = new Vector2(delta.x > 0 ? -size.x : size.x, -96);
            float edge = size.x * .5f - 170;
            if (delta.x < -size.x * .5f + 570) delta.y = Mathf.Min(delta.y, size.y * .5f - 584);
            if (Mathf.Abs(delta.x) < 180 && Mathf.Abs(delta.y + 48) < 54) delta.y = 24;
            string prefix = delta.x < -edge ? "<<  " : delta.x > edge ? ">>  " : "";
            plate.sizeDelta = new Vector2(272,dist <= Radius ? 60 : 38);
            plate.anchoredPosition = dist <= Radius ? new Vector2(0,74) :
                new Vector2(Mathf.Clamp(delta.x,-edge,edge),Mathf.Clamp(delta.y+48,-130,102));
            label.text = dist <= Radius ? $"HOLD  [{key}]    {text}\n{progress:0%}" : $"{prefix}{text}   <color=#FFFFFF>{dist:0} M</color>";
        }

        static string Clock(float seconds) => $"{(int)seconds/60:00}:{(int)seconds%60:00}";

        void Draw()
        {
            xp.text = $"<color=#FF983F>{(Endless ? points : score):N0}</color>   <size=19>PTS    <color=#FF943F>/</color>    {phase}</size>";
            objective.text = (mission ? $"{taskName}   {Mathf.CeilToInt(missionDeadline-Time.time):00}s" :
                exitOpen ? "EXTRACTION AVAILABLE" : Endless ? "SURVIVE   /   ARMORY UPGRADES" : "HOLD THE GENERATOR") +
                $"\n{Clock(Time.time-started)}  /  " + (Time.time-lastAssist < 2 ? "VIPER ASSIST  +50" :
                Time.time-lastKill < 3.5f ? $"CHAIN  x{chain:00}" : "F10  DIRECTOR");
            medalBar.gameObject.SetActive(Time.time < medalUntil);
            medalLabel.text = medal + "    <color=#FF943F>+250</color>";
            radioBar.gameObject.SetActive(Time.time < subtitleUntil);
            Marker(waypoint,mission,beacon,taskName,"T",taskHold/1.5f);
            Marker(rendezvous,exitOpen,exit,"EXTRACT","X",exitHold/3f);
            // Armory waypoint: between rounds, or whenever the points cover the cheapest offer.
            bool shop = Endless && !atArmory && (wave.CurrentPhase == WaveDirector.Phase.Cleared || points >= Cheapest());
            Marker(armoryTag,shop,session.GroundCenter,"ARMORY","",0);
            if (Endless && atArmory)
            {
                ShowArmory();
                remaining.text = $"POINTS  <color=#FFFFFF>{points:N0}</color>    /    [3] [4] [5]  BUY";
                remaining.color = Time.time - shopFlash < .6f ? Danger : Amber;
                countdown.rectTransform.sizeDelta = new Vector2(1072,3);
            }
            if (mission && exitOpen && Mathf.Abs(((RectTransform)waypoint.transform.parent).anchoredPosition.x - ((RectTransform)rendezvous.transform.parent).anchoredPosition.x) < 245 &&
                Mathf.Abs(((RectTransform)waypoint.transform.parent).anchoredPosition.y - ((RectTransform)rendezvous.transform.parent).anchoredPosition.y) < 58)
                ((RectTransform)rendezvous.transform.parent).anchoredPosition += Vector2.down * 60;
            if (choosing)
            {
                float left = Mathf.Max(0,recoveryEnd-Time.time);
                remaining.text = $"AUTO SELECT   [3]    /    {Mathf.CeilToInt(left):00}s";
                countdown.rectTransform.sizeDelta = new Vector2(1072*Mathf.Clamp01(left/wave.IntermissionSeconds),3);
            }
            bool down = ally != null && ally.Action == AllyAction.Down;
            status.text = down ? $"VIPER DOWN    /    {Vector3.Distance(player.transform.position,ally.transform.position):0} M    /    HOLD V    {lastRescue/1.5f:0%}" : "";
            status.rectTransform.anchoredPosition = new Vector2(0,choosing || Endless && atArmory ? -138 : -320);
            if (dashboard.gameObject.activeSelf) DrawDashboard();
        }

        readonly TMP_Text[] rates = new TMP_Text[4], behavior = new TMP_Text[5];
        readonly Image[] utilities = new Image[5];
        TMP_Text model, activeEvent, nextEvent, forecast, confidence, order;
        const TextAnchor Left = TextAnchor.MiddleLeft, Right = TextAnchor.MiddleRight;
        void BuildDashboard()
        {
            dashboard = Block(live,"Adaptive AI",0,0,1,1,new Color(.025f,.033f,.055f,.998f));
            Fill(dashboard);
            var board = Block(dashboard,"Analysis",0,0,1920,1080,Color.clear);
            board.gameObject.AddComponent<HudReveal>();
            Label(board,"BLACKOUT    /    FINAL OPERATION",-450,429,806,46,21,Amber,true,Left);
            Label(board,"AI DIRECTOR",-450,342,814,132,92,Ivory,false,Left);
            debugTitle = Label(board,"",402,357,900,114,24,Ivory,true,Right);
            string[] titles = {"PLAYER PERFORMANCE","WAVE GENERATION","SQUAD DECISIONS"};
            for (int i=0;i<3;i++)
            {
                var column = Block(board,"Section",(i-1)*580,3,544,536,new Color(.078f,.093f,.118f,.98f));
                Block(column,"Edge",0,267,544,2,Rule);
                var tab = Block(column,"Number",-226,221,46,37,Amber);
                Glow(tab, .85f);
                Label(tab,$"0{i+1}",0,0,44,37,24,GameMenu.Ink);
                Label(column,titles[i],36,220,448,54,32,Ivory,false,Left);
                Block(column,"Line",0,175,490,1,Rule);
            }
            string[] labels = { "ACCURACY","SURVIVAL",session.Endless ? "OBJECTIVE" : "GRID","KILL RATE" };
            for (int i=0;i<4;i++)
            {
                float y = 138-i*44;
                Label(board,labels[i],-741,y,165,34,21,Ivory,false,Left);
                var track = Block(board,"Measure",-541,y,232,8,Slate);
                bars[i] = Box("Value",track,new Vector2(0,.5f),Vector2.zero,new Vector2(1,8),Amber);
                rates[i] = Label(board,"",-377,y,84,34,20,Muted,true,Right);
            }
            metrics = Label(board,"",-580,-82,488,118,21,Muted,true,TextAnchor.UpperLeft);
            model = Label(board,"",-580,-165,488,46,25,Amber,false,Left);
            confidence = Label(board,"",-580,-212,488,42,18,Muted,true,Left);
            activeEvent = Label(board,"",0,118,488,86,33,Ivory,false,Left);
            plan = Label(board,"",0,45,488,84,21,Muted,true,Left);
            Block(board,"Line",0,-5,488,1,Rule);
            forecast = Label(board,"",0,-45,488,36,20,Amber,true,Left);
            nextEvent = Label(board,"",0,-100,488,66,30,Ivory,false,Left);
            decisions = Label(board,"",0,-188,488,112,20,Muted,true,Left);
            order = Label(board,"",580,133,488,48,28,Ally,false,Left);
            for(int i=0;i<5;i++)
            {
                float y=68-i*51;
                Label(board,AllyBrain.ActionNames[i],422,y,172,42,21,Ivory,false,Left);
                var track = Block(board,"Weight",620,y,224,8,Slate);
                utilities[i]=Box("Value",track,new Vector2(0,.5f),Vector2.zero,new Vector2(1,8),Ally);
                behavior[i]=Label(board,"",778,y,92,40,21,Muted,true,Right);
            }
            state = Label(board,"",580,-207,488,54,20,Muted,true,Left);
            enemyState = Label(board,"",0,-350,1708,75,23,Ivory,true,Left);
            Block(board,"Rule",0,-432,1708,1,Rule);
            Key(board,"F5","DDA",-854,-480);
            Key(board,"F6 / F7","PRESSURE +/-",-664,-480);
            Key(board,"F9","EXPERIMENTS",-328,-480);
            Key(board,"F11","TACTICAL DATA",-36,-480);
            Key(board,"F12","MODEL",308,-480);
            Key(board,"F10","CLOSE",697,-480,true);
            dashboard.gameObject.SetActive(false);
        }
        TMP_Text enemyState;
        void DrawDashboard()
        {
            var w = session.Tracker.Current;
            var c = DdaModel.Score(session.Profile,w);
            var f = session.Forest;
            var p = f.Predict(c);
            var values = new Vector4(c.accuracy,c.damage,c.generator,c.killRate);
            for (int i=0;i<4;i++)
            {
                bool unused = i == 2 && session.Endless;                  // no generator: the objective term is off
                bars[i].rectTransform.sizeDelta = new Vector2(unused ? 0 : 232 * values[i],8);
                rates[i].text = unused ? "OFF" : $"{values[i]:0%}";
            }
            string label = !f.Available ? "MISSING" : !f.Enabled ? "OFF" : !f.CanBlend(w) ? "WARMUP" :
                p.x > p.y && p.x > p.z ? "STRUGGLING" : p.z > p.y ? "DOMINATING" : "BALANCED";
            debugTitle.text = $"SEED  {session.Seed}     /     WAVE  {wave.CurrentWave:00}     /     DDA  {(session.DdaEnabled ? "ON" : "OFF")}\n" +
                $"PREV  {session.PreviousDifficulty:0.00}     LIVE  {session.Pressure:0.00}     <color=#FF943F>NEXT  {session.PreviewDifficulty:0.00}</color>";
            metrics.text = $"HITS {w.hits}/{w.shots}    KILLS {w.kills}    {w.seconds:0}s\nDAMAGE {w.damageTaken:0}  LOW HP {w.lowestHealth:0%}  {(session.Endless ? $"PTS {this.points:N0}" : $"GRID -{w.generatorLoss:0}")}\nRULE {c.score:0.00}    BLEND {f.Blend(c,w):0.00}";
            model.text = "RANDOM FOREST   /   " + label;
            confidence.text = $"LOW {p.x:0%}     MID {p.y:0%}     HIGH {p.z:0%}";
            var evt = session.CurrentEvent;
            var next = session.NextEvent;
            var points = session.Tactical;
            activeEvent.text = evt == null ? "DEPLOYING" : evt.primary == WaveEvent.ClearNight && Modifier.Length > 0 ? Modifier : evt.Title;
            plan.text = evt == null ? "" : $"{wave.Definition(wave.CurrentWave).perSide*2} REGULAR    CAP {PopulationLimit}\nINTERVAL {wave.spawnInterval:0.00}s    DROP {session.DropRate:0%}";
            forecast.text = $"FORECAST   /   WAVE {wave.CurrentWave+1:00}";
            nextEvent.text = next?.Title ?? "PLANNING";
            decisions.text = $"{wave.Definition(wave.CurrentWave+1).perSide*2} REGULAR    BUDGET {next?.budget:0.0}\nPOINTS {points.points.Count} / {points.candidates} TESTED\nVALID {points.valid}    TRIES {next?.attempts}";
            order.text = ally == null ? "NO SIGNAL" : $"VIPER   /   {ally.Action.ToString().ToUpperInvariant()}    <size=21>{ally.Order.ToString().ToUpperInvariant()}</size>";
            for(int i=0;i<5;i++)
            {
                float v = ally == null ? 0 : ally.Scores[i];
                bool active = ally != null && (int)ally.Action == i;
                behavior[i].text = v.ToString("0.00");
                behavior[i].color = utilities[i].color = active ? Ally : Muted;
                utilities[i].rectTransform.sizeDelta = new Vector2(224*Mathf.Clamp01(v/1.6f),8);
            }
            state.text = $"NEXT SUPPORT WEIGHT   {DdaModel.Output(session.Profile,session.PreviewDifficulty).supportWeight:0.00}";
            enemyState.text = "NO ACTIVE CONTACTS";
            foreach(var e in EnemyHealth.Alive)
            {
                if (e == null || e.IsDead || !e.TryGetComponent<EnemyBrain>(out var brain)) continue;
                enemyState.text = $"<color=#FF943F>{brain.Role}</color>    /    {brain.CurrentState}    /    TARGET  {brain.DebugTarget}    /    MEMORY  {brain.config.memoryTime:0.0}s    /    PURSUIT  {brain.PursuitBias:+0.00;-0.00;0}";
                break;
            }
        }
    }
}
