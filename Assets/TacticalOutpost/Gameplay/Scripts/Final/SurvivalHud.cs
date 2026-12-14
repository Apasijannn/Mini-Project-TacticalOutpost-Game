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
            var tracker = Box("Objectives",live,new Vector2(0,1),new Vector2(43,-395),new Vector2(376,113),Panel).transform;
            Block(tracker,"Signal",-186,0,4,113,Amber);
            xp = Label(tracker,"",5,30,346,38,27,Ivory,false,TextAnchor.MiddleLeft);
            objective = Label(tracker,"",5,-17,346,57,17,Muted,true,TextAnchor.MiddleLeft);
            radioBar = Block(live,"Radio",0,-396,705,42,Panel);
            subtitle = Label(radioBar,"",0,0,682,38,18,Ivory,true);
            medalBar = Block(live,"Medal",0,134,376,52,Panel);
            Block(medalBar,"Top rule",0,25,146,2,Amber);
            medalLabel = Label(medalBar,"",0,0,366,48,25,Amber);
            medalBar.gameObject.SetActive(false);
            waypoint = Label(Block(live,"Relay",0,0,272,44,Panel),"",0,0,266,58,19,Amber);
            rendezvous = Label(Block(live,"Exfil",0,0,272,44,Panel),"",0,0,266,58,19,Ally);
            status = Label(live,"",0,-320,680,42,22,Ally);
            BuildCards();
            BuildDashboard();
        }

        void BuildCards()
        {
            cards = Block(live,"Field upgrades",0,-292,940,138,Color.clear);
            var head = Block(cards,"Offer",0,66,906,35,Ink);
            remaining = Label(head,"",0,0,888,33,18,Muted,true);
            for (int i = 0; i < 3; i++)
            {
                var card = Block(cards,"Choice", (i-1)*306,-10,294,104,Ink);
                Block(card,"Rule",0,51,294,3,i==0 ? Amber : Muted);
                var key = Block(card,"Hotkey",-117,12,36,36,i==0 ? Amber : Ivory);
                Label(key,(i+3).ToString(),0,0,33,34,24,Ink);
                perkTitle[i] = Label(card,"",22,12,220,39,24,Ivory,false,TextAnchor.MiddleLeft);
                perkDesc[i] = Label(card,"",0,-26,277,36,16,Muted,true);
                perkDesc[i].enableAutoSizing = true;
                perkDesc[i].fontSizeMin = 13;
                perkDesc[i].fontSizeMax = 16;
            }
            cards.gameObject.SetActive(false);
        }

        static string PerkTitle(int i) => i < 6 ? Names[i] : i == 6 ? "TRAUMA KIT" : i == 7 ? "GRID PATCH" : "BOUNTY";
        void ShowCards()
        {
            for (int i=0;i<3;i++)
            {
                int id = (int)options[i];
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
            label.text = dist <= Radius ? $"HOLD  [{key}]    {text}\n{progress:0%}" : $"{prefix}{text}   {dist:0} M";
        }

        static string Clock(float seconds) => $"{(int)seconds/60:00}:{(int)seconds%60:00}";

        void Draw()
        {
            xp.text = $"<color=#FF983F>{score:N0}</color>   <size=18>PTS     /     {phase}</size>";
            objective.text = (mission ? $"{taskName}   {Mathf.CeilToInt(missionDeadline-Time.time):00}s" :
                exitOpen ? "EXTRACTION AVAILABLE" : "HOLD THE GENERATOR") +
                $"\n{Clock(Time.time-started)}  /  " + (Time.time-lastAssist < 2 ? "VIPER ASSIST  +50" :
                Time.time-lastKill < 3.5f ? $"CHAIN  x{chain:00}" : "F10  DIRECTOR");
            medalBar.gameObject.SetActive(Time.time < medalUntil);
            medalLabel.text = medal + "    <color=#EDF6FF>+250</color>";
            radioBar.gameObject.SetActive(Time.time < subtitleUntil);
            Marker(waypoint,mission,beacon,taskName,"T",taskHold/1.5f);
            Marker(rendezvous,exitOpen,exit,"EXTRACT","X",exitHold/3f);
            if (mission && exitOpen && Mathf.Abs(((RectTransform)waypoint.transform.parent).anchoredPosition.x - ((RectTransform)rendezvous.transform.parent).anchoredPosition.x) < 245 &&
                Mathf.Abs(((RectTransform)waypoint.transform.parent).anchoredPosition.y - ((RectTransform)rendezvous.transform.parent).anchoredPosition.y) < 58)
                ((RectTransform)rendezvous.transform.parent).anchoredPosition += Vector2.down * 60;
            if (choosing) remaining.text = $"FIELD UPGRADE     /     SELECT  3   4   5      /      AUTO  [3]  IN  {Mathf.Max(0,Mathf.CeilToInt(recoveryEnd-Time.time)):00}s";
            bool down = ally != null && ally.Action == AllyAction.Down;
            status.text = down ? $"VIPER DOWN    /    {Vector3.Distance(player.transform.position,ally.transform.position):0} M    /    HOLD V    {lastRescue/1.5f:0%}" : "";
            status.rectTransform.anchoredPosition = new Vector2(0,choosing ? -138 : -320);
            if (dashboard.gameObject.activeSelf) DrawDashboard();
        }

        void BuildDashboard()
        {
            dashboard = Block(live,"Adaptive AI",0,0,1380,646,new Color(.018f,.028f,.044f,1));
            Block(dashboard,"Top edge",0,322,1380,4,Amber);
            Label(dashboard,"AI DIRECTOR",-451,252,392,80,53,Ivory,false,TextAnchor.MiddleLeft);
            debugTitle = Label(dashboard,"",245,248,800,68,20,Amber,true,TextAnchor.MiddleRight);
            string[] titles = {"01    PLAYER TELEMETRY","02    WAVE GENERATION","03    SQUAD DECISIONS"};
            for (int i=0;i<3;i++)
            {
                var bg = Block(dashboard,"Section",(i-1)*440,0,420,402,Slate);
                Label(bg,titles[i],0,160,370,40,24,i==2 ? Ally : Amber,false,TextAnchor.MiddleLeft);
                Block(bg,"Rule",0,127,370,1,Muted);
            }
            string[] labels = { "ACCURACY","SURVIVAL","GRID","KILL RATE" };
            for (int i=0;i<4;i++)
            {
                float y = 95-i*36;
                Label(dashboard,labels[i],-554,y,142,27,17,Ivory,true,TextAnchor.MiddleLeft);
                var track = Block(dashboard,"Measure",-367,y,220,8,Ink);
                bars[i] = Box("Value",track,new Vector2(0,.5f),Vector2.zero,new Vector2(1,8),Amber);
            }
            metrics = Label(dashboard,"",-440,-109,370,156,18,Muted,true,TextAnchor.UpperLeft);
            plan = Label(dashboard,"",0,-31,370,291,19,Ivory,true,TextAnchor.UpperLeft);
            decisions = Label(dashboard,"",440,-31,370,291,19,Ivory,true,TextAnchor.UpperLeft);
            state = Label(dashboard,"",0,-242,1300,39,18,Ally,true);
            Label(dashboard,"F5  DDA      F6 / F7  PRESSURE +/-      F9  EXPERIMENTS      F10  CLOSE      F11  POINTS      F12  MODEL",0,-289,1300,32,17,Muted,true);
            dashboard.gameObject.SetActive(false);
        }

        void DrawDashboard()
        {
            var w = session.Tracker.Current;
            var c = DdaModel.Score(session.Profile,w);
            var f = session.Forest;
            var probabilities = f.Predict(c);
            float mixed = f.Blend(c,w);
            var values = new Vector4(c.accuracy,c.damage,c.generator,c.killRate);
            for (int i=0;i<4;i++) bars[i].rectTransform.sizeDelta = new Vector2(220 * values[i],8);
            string label = !f.Available ? "MISSING" : !f.Enabled ? "OFF" : !f.CanBlend(w) ? "WARMUP" :
                probabilities.x > probabilities.y && probabilities.x > probabilities.z ? "STRUGGLING" :
                probabilities.z > probabilities.y ? "DOMINATING" : "BALANCED";
            debugTitle.text = $"SEED  {session.Seed}    /    WAVE  {wave.CurrentWave:00}    /    DDA  {(session.DdaEnabled ? "ON" : "OFF")}\n" +
                $"PREV  {session.PreviousDifficulty:0.00}     LIVE  {session.Pressure:0.00}     NEXT  {session.PreviewDifficulty:0.00}";
            metrics.text = $"HITS {w.hits}/{w.shots}   KILLS {w.kills}   {w.seconds:0}s\nDAMAGE {w.damageTaken:0}   GRID -{w.generatorLoss:0}\n" +
                $"RULE {c.score:0.00}   BLEND {mixed:0.00}\nFOREST  /  {label}\nP  {probabilities.x:0%}   {probabilities.y:0%}   {probabilities.z:0%}";
            var evt = session.CurrentEvent;
            var next = session.NextEvent;
            var points = session.Tactical;
            var predicted = DdaModel.Output(session.Profile,session.PreviewDifficulty);
            string eventName = evt != null && evt.primary == WaveEvent.ClearNight && Modifier.Length > 0 ? Modifier : evt?.Title;
            plan.text = (evt == null ? "DEPLOYING" : eventName + $"\n{wave.Definition(wave.CurrentWave).perSide*2} NORMAL   CAP {PopulationLimit}\nINTERVAL {wave.spawnInterval:0.00}s  DROP {session.DropRate:0%}") +
                $"\n\n<color=#FF983F>FORECAST   /   W{wave.CurrentWave+1:00}</color>\n{next?.Title}\n{wave.Definition(wave.CurrentWave+1).perSide*2} NORMAL   BUDGET {next?.budget:0.0}\n" +
                $"POINTS {points.points.Count} / {points.candidates} TESTED\nVALID {points.valid}    TRIES {next?.attempts}";
            decisions.text = ally == null ? "NO SIGNAL" :
                $"VIPER   /   {ally.Action.ToString().ToUpperInvariant()}\nORDER   /   {ally.Order.ToString().ToUpperInvariant()}\n\n" +
                $"DEFEND         {ally.Scores[0]:0.00}\nINTERCEPT      {ally.Scores[1]:0.00}\nSUPPORT        {ally.Scores[2]:0.00}\nREPAIR         {ally.Scores[3]:0.00}\nRETREAT        {ally.Scores[4]:0.00}\n\n" +
                $"NEXT SUPPORT   {predicted.supportWeight:0.00}";
            state.text = "NO ACTIVE CONTACTS";
            foreach (var e in EnemyHealth.Alive)
            {
                if (e == null || e.IsDead || !e.TryGetComponent<EnemyBrain>(out var brain)) continue;
                state.text = $"{brain.Role}    /    {brain.CurrentState}    /    TARGET  {brain.DebugTarget}    /    MEMORY  {brain.config.memoryTime:0.0}s    /    PURSUIT  {brain.PursuitBias:+0.00;-0.00;0}";
                break;
            }
        }
    }
}
