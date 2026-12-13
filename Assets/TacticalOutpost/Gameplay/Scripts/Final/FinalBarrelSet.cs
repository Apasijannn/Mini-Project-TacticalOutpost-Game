using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Outpost.Final
{
    internal sealed class FinalBarrelSet : MonoBehaviour
    {
        const string FireMarker = "Burning barrel - visual only";
        FinalBarrelVisuals.SharedAssets assets;

        internal void Bind(FinalSession session, GeneratorDestruction effects)
        {
            var settings = session.Profile.explosiveBarrels;
            if (!settings.enabled) return;

            // All burning-barrel prefabs have this authored child. Scan the loaded map
            // once so duplicates and relocated props don't need a name in the profile.
            var scene = SceneManager.GetSceneByPath(IndustrialGameSession.EnvironmentScene);
            var nodes = new List<Transform>();
            FinalBarrelBlast blast = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.activeInHierarchy) continue;
                root.GetComponentsInChildren(false, nodes);
                foreach (var fire in nodes)
                {
                    if (fire.name != FireMarker) continue;
                    var site = fire.parent;
                    if (site.TryGetComponent<FinalExplosiveBarrel>(out _)) continue;

                    var shell = site.GetComponentInChildren<MeshCollider>();
                    if (shell == null || !shell.enabled)
                    {
                        Debug.LogWarning("[FINAL] Burning barrel needs an enabled shell collider: " + site.name, site);
                        continue;
                    }

                    assets ??= new FinalBarrelVisuals.SharedAssets(effects.explosion, effects.tankBlastSound, settings.fuseDelay);
                    blast ??= new FinalBarrelBlast(settings);
                    var visuals = new FinalBarrelVisuals(site, shell, fire, assets);
                    site.gameObject.AddComponent<FinalExplosiveBarrel>().Bind(session, shell, settings.fuseDelay, blast, visuals);
                }
            }
        }

        void OnDestroy() { assets?.Dispose(); }
    }
}
