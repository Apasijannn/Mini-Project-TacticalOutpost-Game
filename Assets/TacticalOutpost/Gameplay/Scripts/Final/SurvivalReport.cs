using UnityEngine;
using Outpost.Player;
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
            foreach (var source in motor.GetComponents<AudioSource>()) source.Stop();
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas != hud && canvas.renderMode == RenderMode.ScreenSpaceOverlay) canvas.enabled = false;
            if (exitRing != null) exitRing.enabled = false;
            evac = Block(hud.transform,"Evacuation",0,0,1,1,Color.clear);
            Fill(evac);
            Box("Letterbox",evac,new Vector2(.5f,0),Vector2.zero,new Vector2(6000,127),Color.black);
            Box("Letterbox",evac,new Vector2(.5f,1),Vector2.zero,new Vector2(6000,127),Color.black);
            Block(evac,"Evac backing",0,-304,830,145,Panel);
            Label(evac,"EXTRACTION CONFIRMED",0,-278,820,78,52,Ivory);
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
            var background = Block(hud.transform,"Debrief",0,0,1,1,new Color(.01f,.016f,.03f,.82f));
            Fill(background);
            var panel = Block(background,"Results",0,0,1270,678,Ink);
            Color accent = extracted ? Ally : Danger;
            Block(panel,"Rule",0,335,1270,6,accent);
            var w = session.Tracker.Total;
            if (score > best && !Application.isBatchMode)
            {
                PlayerPrefs.SetInt(BestKey + FinalMode.SelectedMap, score);
                PlayerPrefs.Save();
            }
            Label(panel,"BLACKOUT    /    AFTER ACTION REPORT",0,276,1150,44,22,accent,true,TextAnchor.MiddleLeft);
            Label(panel,extracted ? "EXTRACTED" : lostGrid ? "GRID LOST" : "OPERATOR DOWN",0,188,1150,110,80,Ivory,false,TextAnchor.MiddleLeft);
            Label(panel,$"{score:N0}  PTS",0,192,1150,90,54,Amber,false,TextAnchor.MiddleRight);
            Label(panel,$"BEST   {Mathf.Max(score,best):N0}",0,133,1150,40,19,Muted,true,TextAnchor.MiddleRight);
            string[] names = {"WAVE REACHED","ELIMINATIONS","ACCURACY","TIME HELD"};
            string[] values = {wave.CurrentWave.ToString("00"),w.kills.ToString(),w.Accuracy.ToString("0%"),Clock(runTime)};
            for (int i=0;i<4;i++)
            {
                var tile = Block(panel,names[i],(i-1.5f)*293,29,280,136,Slate);
                Label(tile,names[i],0,38,255,35,19,Muted,true);
                Label(tile,values[i],0,-16,255,72,52,Ivory);
            }
            Label(panel,$"CLEARED    {completed}       BEST CHAIN    {bestChain}       MEDALS    {medalCount}       RELAYS    {restored}",0,-94,1160,46,23,Ivory,true);
            Label(panel,$"VIPER    {w.allyKills} KILLS    /    {assists} ASSISTS    /    {saves} REVIVES        GRID LOSS    {w.generatorLoss:0}",0,-145,1160,42,20,Ally,true);
            Label(panel,$"{FinalMode.SelectedMap.ToString().ToUpperInvariant()}    /    SEED {session.Seed}    /    FINAL PRESSURE {session.Pressure:0.00}",0,-201,1160,42,19,Muted,true);
            Block(panel,"Bottom rule",0,-238,1150,1,Muted);
            Label(panel,"[ ENTER ]   REDEPLOY                [ B ]   MAIN MENU",0,-284,1150,55,25,Amber);
        }
    }
}
