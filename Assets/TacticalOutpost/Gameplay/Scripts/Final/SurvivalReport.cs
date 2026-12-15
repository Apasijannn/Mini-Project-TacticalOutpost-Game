using UnityEngine;
using Outpost.Player;
using Outpost.UI;
using static Outpost.UI.HudStyle;

namespace Outpost.Final
{
    internal sealed partial class SurvivalRun
    {
        void BeginEvacuation()
        {
            var cam = motor.playerCamera.transform;
            cameraStart = cam.position;
            cameraRotation = cam.rotation;
            motor.enabled = false;
            foreach (var item in motor.GetComponentsInChildren<FpsWeapon>(true)) item.gameObject.SetActive(false);
            foreach (var grenade in motor.GetComponentsInChildren<FpsGrenade>(true)) grenade.ForceStow();
            foreach (var source in motor.GetComponents<AudioSource>()) source.Stop();
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas != hud && canvas.renderMode == RenderMode.ScreenSpaceOverlay) canvas.enabled = false;
            if (exitRing != null) exitRing.enabled = false;
            evac = Block(hud.transform,"Evacuation",0,0,1,1,Color.clear);
            Fill(evac);
            Box("Letterbox",evac,new Vector2(.5f,0),Vector2.zero,new Vector2(6000,127),Color.black);
            Box("Letterbox",evac,new Vector2(.5f,1),Vector2.zero,new Vector2(6000,127),Color.black);
            Fade("Evac backing",evac,Mid,new Vector2(0,-304),new Vector2(1100,164));
            Block(evac,"Signal",0,-224,160,4,Amber);
            Label(evac,"EXTRACTION CONFIRMED",0,-278,1020,92,64,Ivory);
            Label(evac,"OUTPOST   /   RETURNING TO BASE",0,-338,780,40,22,Amber,true);
            Radio("COMMAND","Extraction confirmed.","extract");
        }

        void AnimateEvacuation(float elapsed)
        {
            if (ReportVisible) return;
            float t = Mathf.SmoothStep(0,1,elapsed/2f);
            var cam = motor.playerCamera.transform;
            float height = Physics.Raycast(cameraStart, Vector3.up, out var hit, 9f, ~((1<<8)|(1<<9)|(1<<14)), QueryTriggerInteraction.Ignore) ?
                Mathf.Max(0,hit.distance-.25f) : 9f;
            cam.position = cameraStart + Vector3.up * (height * t);
            cam.rotation = Quaternion.Slerp(cameraRotation,Quaternion.LookRotation(session.GroundCenter - cam.position),t);
        }

        void Report()
        {
            ReportVisible = true;
            Time.timeScale = 0;
            if (PlayerDeathView.Instance != null && PlayerDeathView.Instance.IsActive) PlayerDeathView.Instance.enabled = false;
            if (evac != null) evac.gameObject.SetActive(false);
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas != hud && canvas.renderMode == RenderMode.ScreenSpaceOverlay) canvas.enabled = false;
            hud.gameObject.SetActive(true);
            hud.enabled = true;
            hud.sortingOrder = 31000;
            // Live operator on the right, score sheet on a dark band at the left.
            FrontView.Show();
            var background = Block(hud.transform,"Debrief",0,0,1,1,new Color(.018f,.024f,.04f,.28f));
            Fill(background);
            var panel = Block(background,"Results",0,0,1920,1080,Color.clear);
            var band = Block(background,"Score band",0,0,1,1,new Color(.018f,.024f,.04f,.97f));
            Fill(band);
            ((RectTransform)band).anchorMax = new Vector2(.5f,1);
            band.SetAsFirstSibling();
            var seam = Fade("Left falloff",panel,new Vector2(0,.5f),new Vector2(950,0),new Vector2(312,1080));
            seam.color = new Color(.018f,.024f,.04f,1);
            var ember = Block(panel,"Embers",0,0,1920,1080,Color.clear);
            var dust = new GameObject("Sparks", typeof(RectTransform),typeof(MenuEmbers));
            dust.transform.SetParent(ember,false);
            Fill(dust.transform);
            dust.GetComponent<MenuEmbers>().raycastTarget = false;
            var w = session.Tracker.Total;
            if (score > best && !Application.isBatchMode)
            {
                PlayerPrefs.SetInt(BestKey + FinalMode.SelectedMap, score);
                PlayerPrefs.Save();
            }
            var ledger = Block(panel,"Score sheet",0,0,1920,1080,Color.clear);
            ledger.gameObject.AddComponent<HudReveal>();
            void Left(string text, float x, float y, int size, Color color, bool mono=false, float width=930)
            {
                Label(ledger,text,x+width*.5f,y,width,size*1.48f,size,color,mono,TextAnchor.MiddleLeft);
            }
            string map = FinalMode.SelectedMap == FinalMode.Map.Industrial ? "INDUSTRIAL OUTPOST" : "DEAD DISTRICT";
            Left("BLACKOUT    /    AFTER ACTION REPORT",-854,436,23,Amber,true);
            var verdict = Label(ledger,extracted ? "EXTRACTED" : lostGrid ? "GRID LOST" : "OPERATOR DOWN",
                -384,322,950,172,125,Ivory,false,TextAnchor.MiddleLeft);
            verdict.rectTransform.localRotation = Quaternion.Euler(0,0,-1.8f);
            var stamp = Block(ledger,"Outcome",-721,208,266,42,extracted ? Amber : Danger);
            if (extracted) Glow(stamp);
            Label(stamp,extracted ? "MISSION COMPLETE" : "MISSION FAILED",0,0,262,40,26,GameMenu.Ink);
            Left(map,-430,208,21,Muted,true,430);
            Left($"{score:N0} <size=32>PTS</size>",-854,97,84,Amber,false,580);
            Label(ledger,$"PERSONAL BEST\n<size=32><color=#FFFFFF>{Mathf.Max(score,best):N0}</color></size>",-173,96,304,94,19,Muted,true,TextAnchor.MiddleRight);
            string[] names = {Endless ? "ROUNDS" : "WAVE","ELIMINATIONS","ACCURACY",Endless ? "TIME ALIVE" : "TIME HELD"};
            string[] values = {wave.CurrentWave.ToString("00"),w.kills.ToString(),w.Accuracy.ToString("0%"),Clock(runTime)};
            for(int i=0;i<4;i++)
            {
                float x=-854+215*i;
                Block(ledger,"Stat rule",x+94,17,188,2,i==0?Amber:Rule);
                Left(names[i],x,-20,20,Muted,true,210);
                Left(values[i],x,-81,54,Ivory,false,209);
            }
            string[] titles={"WAVES CLEARED","BEST CHAIN","MEDALS","RELAYS","VIPER KILLS","ASSISTS","REVIVES",Endless ? "UPGRADES BOUGHT" : "GRID LOSS"};
            int[] totals={completed,bestChain,medalCount,restored,w.allyKills,assists,saves,Endless ? bought : Mathf.RoundToInt(w.generatorLoss)};
            for(int i=0;i<8;i++)
            {
                float x=-854+i%2*442, y=-167-i/2*51;
                Block(ledger,"Rule",x+195,y+25,390,1,Rule);
                Left(titles[i],x,y,21,Muted,false,265);
                Label(ledger,totals[i].ToString(),x+330,y,120,40,24,Ivory,true,TextAnchor.MiddleRight);
            }
            Left($"SEED  {session.Seed}     /     FINAL PRESSURE  {session.Pressure:0.00}",-854,-388,18,Muted,true);
            Block(panel,"Footer",0,-481,1920,118,new Color(.01f,.014f,.02f,.88f));
            Block(panel,"Rule",0,-432,1708,1,Rule);
            Key(panel,"ENTER","REDEPLOY",-854,-476,true);
            Key(panel,"B","MAIN MENU",-584,-476);
            Label(panel,Endless ? "DEAD DISTRICT    /    ENDLESS SURVIVAL" : "FINAL OPERATION    /    ENDLESS SURVIVAL",519,-476,670,42,19,Muted,true,TextAnchor.MiddleRight);
        }
    }
}
