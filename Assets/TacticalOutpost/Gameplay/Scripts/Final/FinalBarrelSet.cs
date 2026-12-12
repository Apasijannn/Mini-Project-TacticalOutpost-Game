using UnityEngine;
using UnityEngine.SceneManagement;

namespace Outpost.Final
{
    internal sealed class FinalBarrelSet : MonoBehaviour
    {
        const string ScatterGroup = "Burning barrels - visible road scatter";
        FinalBarrelVisuals.SharedAssets assets;

        internal void Bind(FinalSession session, GeneratorDestruction effects)
        {
            var settings = session.Profile.explosiveBarrels;
            if (settings.sites.Length == 0) return;

            var scene = SceneManager.GetSceneByPath(IndustrialGameSession.EnvironmentScene);
            Transform scatter = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                scatter = root.transform.Find(ScatterGroup);
                if (scatter != null) break;
            }
            if (scatter == null)
            {
                Debug.LogWarning("[FINAL] Explosive barrel placements not found in the industrial map.", this);
                return;
            }

            FinalBarrelBlast blast = null;
            foreach (var path in settings.sites)
            {
                var site = scatter.Find(path);
                if (site == null)
                {
                    Debug.LogWarning("[FINAL] Explosive barrel placement not found: " + path, this);
                    continue;
                }
                if (site.TryGetComponent<FinalExplosiveBarrel>(out _)) continue;

                var shell = site.GetComponentInChildren<MeshCollider>();
                var fire = site.Find("Burning barrel - visual only");
                if (shell == null || fire == null)
                {
                    Debug.LogWarning("[FINAL] Explosive barrel placement must use an authored barrel: " + path, this);
                    continue;
                }

                assets ??= new FinalBarrelVisuals.SharedAssets(effects.explosion, effects.tankBlastSound, settings.fuseDelay);
                blast ??= new FinalBarrelBlast(settings);
                var visuals = new FinalBarrelVisuals(site, shell, fire, assets, FinalExplosiveBarrel.RequiredHits);
                site.gameObject.AddComponent<FinalExplosiveBarrel>().Bind(session, shell, settings.fuseDelay, blast, visuals);
            }
        }

        void OnDestroy() { assets?.Dispose(); }
    }
}
