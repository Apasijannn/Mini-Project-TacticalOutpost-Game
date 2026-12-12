using UnityEngine;
using UnityEngine.SceneManagement;

namespace Outpost.Final
{
    internal sealed class FinalBarrelSet : MonoBehaviour
    {
        const string ScatterGroup = "Burning barrels - visible road scatter";
        static readonly string[] Sites = { "Burning Custom barrel 7", "Burning Biohazard barrel 16" };

        Material signal;
        AudioClip hiss;

        internal void Bind(FinalSession session, GeneratorDestruction effects)
        {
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

            signal = new Material(Shader.Find("Sprites/Default")) { name = "Barrel fuse signal" };
            hiss = CreateHiss();
            foreach (var name in Sites)
            {
                var barrel = scatter.Find(name);
                if (barrel == null)
                {
                    Debug.LogWarning("[FINAL] Explosive barrel placement not found: " + name, this);
                    continue;
                }
                barrel.gameObject.AddComponent<FinalExplosiveBarrel>().Bind(session, effects, signal, hiss);
            }
        }

        static AudioClip CreateHiss()
        {
            const int sampleRate = 16000;
            var samples = new float[Mathf.RoundToInt(sampleRate * FinalExplosiveBarrel.FuseDelay)];
            uint seed = 761u;
            float low = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                float noise = (seed >> 16) / 32768f - 1f;
                low += (noise - low) * 0.1f;
                float t = i / (float)samples.Length;
                float envelope = Mathf.Min(Mathf.Min(t * 14f, (1f - t) * 18f), 1f);
                samples[i] = (noise - low) * envelope * (0.14f + t * 0.2f);
            }
            var clip = AudioClip.Create("Barrel fuse hiss", samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void OnDestroy()
        {
            if (signal != null) Destroy(signal);
            if (hiss != null) Destroy(hiss);
        }
    }
}
