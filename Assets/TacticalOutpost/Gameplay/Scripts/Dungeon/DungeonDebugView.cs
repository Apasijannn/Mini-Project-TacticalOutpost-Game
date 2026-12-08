using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Outpost.Enemy;
using Outpost.Player;

namespace Outpost.Dungeon
{
    /// <summary>
    /// Panel mode Dungeon. Ringkas selalu tampil (seed + algoritma + hotkey). F10 = status runtime + peta grid
    /// (room, corridor, route, start, goal, zombie hidup, boss, supply, relay, posisi player).
    /// F5 path guide, F6 seed baru, F7 ulangi seed, F9 eksperimen otomatis, F11 demo teleport dekat goal, F12 ganti BSP ↔ Random Walk.
    /// </summary>
    public sealed class DungeonDebugView : MonoBehaviour
    {
        bool details;
        GUIStyle label;
        Texture2D map, ammoIcon;
        int mapSeed = int.MinValue;

        void Update()
        {
            var s = DungeonSession.Instance;
            var kb = Keyboard.current;
            if (s == null || !s.Ready || kb == null) return;
            if (kb.f10Key.wasPressedThisFrame) details = !details;
            if (kb.f5Key.wasPressedThisFrame) { s.ShowPath = !s.ShowPath; HudEvents.ShowToast(s.ShowPath ? "PATH GUIDE ON" : "PATH GUIDE OFF", new Color(1f, .82f, .35f)); }
            if (kb.f6Key.wasPressedThisFrame) DungeonMode.Restart(System.Environment.TickCount & 0x7fffff);
            if (kb.f7Key.wasPressedThisFrame) DungeonMode.Restart(s.Seed);
            if (kb.f11Key.wasPressedThisFrame) s.DemoTeleportNearGoal();   // demo pesan goal tanpa berjalan jauh
            if (kb.f12Key.wasPressedThisFrame)
            {
                DungeonMode.AlgorithmOverride = s.Algorithm == DungeonAlgorithm.BSP ? DungeonAlgorithm.RandomWalk : DungeonAlgorithm.BSP;
                DungeonMode.Restart(s.Seed);
            }
            if (kb.f9Key.wasPressedThisFrame && Time.timeScale > 0f)
            {
                var report = DungeonExperiments.Run(s);
                HudEvents.ShowToast("DUNGEON EXPERIMENTS SAVED: " + System.IO.Path.GetFileName(report), new Color(.5f, 1f, .6f));
            }
        }

        void OnDestroy() { if (map != null) Destroy(map); if (ammoIcon != null) Destroy(ammoIcon); }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var s = DungeonSession.Instance;
            if (s == null || !s.Ready || s.Layout == null) return;
            var view = PlayerDeathView.Instance;
            if (view != null && view.IsActive) return;
            if (label == null) label = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = false };
            if (!details)
            {
                Panel(new List<string> { "DUNGEON  //  SEED " + s.Seed + "  //  " + s.Algorithm, "F10 map & status  |  F5 route  |  F6 new seed  |  F7 replay" }, 420f);
                return;
            }

            DrawMap(s);
            var w = s.World;
            var ob = s.Objectives;
            var locked = ob != null ? ob.LockedRoom : null;
            var boss = ob == null ? "N/A" : ob.BossDeferred && !ob.BossSpawned ? "WAITING" : ob.Boss == null ? "NONE" : ob.Boss.IsDead ? "DEFEATED" : "ACTIVE";
            var lines = new List<string>
            {
                "DUNGEON  //  SEED " + s.Seed + "  //  " + s.Algorithm,
                "OBJECTIVE  " + (ob != null ? ob.ObjectiveText() : "REACH THE GENERATOR"),
                "ROOMS CLEARED  " + (ob != null ? ob.RoomsCleared : 0) + "/" + (ob != null ? ob.locks.Count : 0) + "  //  LOCKED " + (locked != null ? (locked.room + 1).ToString() : "NONE"),
                "ZOMBIES  " + s.EnemiesAlive + "/" + s.enemies.Count + "  //  KILLS " + s.Kills + "  //  BOSS " + boss,
                "TIME  " + DungeonSession.FormatTime(s.ElapsedTime) + "  //  DISTANCE " + Mathf.RoundToInt(s.RemainingCells * w.tile) + " m",
                "NAVMESH  " + w.navReport,
                "F10 hide  |  E interact  |  F5 route  |  F6 new seed  |  F7 replay"
            };
            Panel(lines, 500f);
        }
        // ---------------------------------------------------------------- peta grid

        static readonly Color CWall = new Color(.07f, .08f, .09f, .92f), CFloor = new Color(.42f, .44f, .45f, .95f), CCorridor = new Color(.62f, .6f, .52f, .95f);
        static readonly Color CPath = new Color(.15f, .6f, 1f, 1f), CStart = new Color(.2f, 1f, .35f, 1f), CGoal = new Color(1f, .2f, .15f, 1f);
        static readonly Color CEnemy = new Color(1f, .7f, .2f, 1f), CBoss = new Color(1f, .16f, .12f, 1f), CItem = new Color(.3f, .85f, 1f, 1f), CRelay = new Color(.8f, 1f, .2f, 1f), CLeaf = new Color(1f, 1f, 1f, .5f);
        static readonly Color CRoomAlt = new Color(.48f, .46f, .41f, .95f);

        void BuildMap(DungeonSession s)
        {
            var L = s.Layout;
            if (map != null) Destroy(map);
            map = new Texture2D(L.width, L.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < L.width; x++)
                for (int y = 0; y < L.height; y++)
                {
                    Color c = CWall;
                    if (L.grid[x, y] != TileType.Wall)
                    {
                        c = L.roomId[x, y] >= 0 ? (L.roomId[x, y] % 2 == 0 ? CFloor : CRoomAlt) : CCorridor;
                        if (L.roomId[x, y] >= 0 && L.safeRooms.Contains(L.roomId[x, y])) c = Color.Lerp(c, CStart, .25f);
                    }
                    map.SetPixel(x, y, c);
                }
            foreach (var leaf in L.leafNodes)
            {
                for (int x = leaf.x; x < leaf.x + leaf.width; x++) { Blend(x, leaf.y); Blend(x, leaf.y + leaf.height - 1); }
                for (int y = leaf.y; y < leaf.y + leaf.height; y++) { Blend(leaf.x, y); Blend(leaf.x + leaf.width - 1, y); }
            }
            foreach (var c in L.criticalPath) map.SetPixel(c.x, c.y, Color.Lerp(map.GetPixel(c.x, c.y), CPath, .8f));
            map.SetPixel(L.startPosition.x, L.startPosition.y, CStart);
            map.SetPixel(L.goalPosition.x, L.goalPosition.y, CGoal);
            map.Apply();
            mapSeed = s.Seed;
        }

        void Blend(int x, int y)
        {
            if (x < 0 || y < 0 || x >= map.width || y >= map.height) return;
            map.SetPixel(x, y, Color.Lerp(map.GetPixel(x, y), CLeaf, .45f));
        }

        void DrawMap(DungeonSession s)
        {
            if (map == null || mapSeed != s.Seed) BuildMap(s);
            var L = s.Layout;
            float px = Mathf.Floor(Mathf.Min(560f / L.width, 420f / L.height));
            px = Mathf.Max(3f, px);
            var rect = new Rect(14f, Screen.height - L.height * px - 64f, L.width * px, L.height * px);
            GUI.Box(new Rect(rect.x - 6f, rect.y - 24f, rect.width + 12f, rect.height + 52f), GUIContent.none);
            label.normal.textColor = new Color(1f, .86f, .45f);
            GUI.Label(new Rect(rect.x, rect.y - 21f, rect.width, 18f), "DUNGEON MAP  //  " + L.width + "x" + L.height + "  //  blue = route", label);
            // Texture (0,0) di kiri bawah = cell (0,0) = arah -X/-Z dunia: sama dengan orientasi minimap dari atas.
            GUI.DrawTexture(rect, map);
            var objectives = s.Objectives;
            foreach (var q in L.placements)
            {
                if (q.kind == PlaceKind.Item)
                {
                    if (q.id == "Ammo") Bullet(rect, px, q.cell);
                    else Dot(rect, px, q.cell, CItem, 0.5f);
                }
                else if (q.kind == PlaceKind.Boss && (objectives == null || objectives.BossDeferred && !objectives.BossSpawned)) Dot(rect, px, q.cell, CBoss, 0.8f);
            }
            // Posisi player & enemy hidup (real time).
            var hp = PlayerHealth.Instance;
            foreach (var e in s.enemies)
            {
                if (e == null || e.IsDead) continue;
                bool boss = e.config != null && e.config.kind == EnemyKind.Boss;
                Dot(rect, px, s.World.WorldToCell(e.transform.position), boss ? CBoss : CEnemy, boss ? 0.85f : 0.55f);
            }
            if (hp != null) Dot(rect, px, s.World.WorldToCell(hp.transform.position), Color.white, 0.75f);
            label.normal.textColor = Color.white;
            GUI.Label(new Rect(rect.x, rect.yMax + 4f, rect.width + 200f, 18f),
                "S start  G goal  blue route  gold zombie  red boss  bullet = ammo  cyan dot = medkit  lime relay  white = you", label);
            if (objectives != null)
                foreach (var r in objectives.relays)
                    Dot(rect, px, r.cell, r.active ? new Color(.3f, 1f, .45f) : new Color(.8f, 1f, .2f), 0.65f);
        }

        static void Dot(Rect rect, float px, Vector2Int c, Color color, float size)
        {
            var prev = GUI.color; GUI.color = color;
            float d = Mathf.Max(3f, px * size);
            GUI.DrawTexture(new Rect(rect.x + (c.x + 0.5f) * px - d * .5f, rect.yMax - (c.y + 0.5f) * px - d * .5f, d, d), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        void Bullet(Rect rect, float px, Vector2Int c)
        {
            if (ammoIcon == null)
            {
                ammoIcon = new Texture2D(9, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 16; y++)
                {
                    int halfWidth = y < 2 ? 4 : y < 11 ? 3 : Mathf.Max(0, 14 - y);
                    for (int x = 0; x < 9; x++) ammoIcon.SetPixel(x, y, Mathf.Abs(x - 4) <= halfWidth ? Color.white : Color.clear);
                }
                Debug.Assert(ammoIcon.GetPixel(4, 15).a > 0.5f && ammoIcon.GetPixel(0, 15).a < 0.5f, "Ammo map marker should have a centered bullet tip.");
                ammoIcon.Apply(false, true);
            }
            var prev = GUI.color; GUI.color = CItem;
            float w = Mathf.Max(2.5f, px * 0.42f), h = Mathf.Max(5f, px * 0.85f);
            GUI.DrawTexture(new Rect(rect.x + (c.x + 0.5f) * px - w * .5f, rect.yMax - (c.y + 0.5f) * px - h * .5f, w, h), ammoIcon);
            GUI.color = prev;
        }

        void Panel(List<string> lines, float width)
        {
            float h = 16f * lines.Count + 12f;
            var rect = new Rect(Screen.width - width - 10f, 120f, width, h);
            GUI.Box(rect, GUIContent.none);
            label.normal.textColor = new Color(1f, .86f, .45f);
            for (int i = 0; i < lines.Count; i++) GUI.Label(new Rect(rect.x + 8f, rect.y + 5f + i * 16f, width - 12f, 18f), lines[i], label);
        }
    }
}
