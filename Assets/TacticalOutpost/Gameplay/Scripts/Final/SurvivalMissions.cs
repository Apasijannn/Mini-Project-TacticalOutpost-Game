using Outpost.Enemy;
using Outpost.Env;
using Outpost.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Outpost.Final
{
    internal sealed partial class SurvivalRun
    {
        Vector3 beacon, exit;
        bool exitOpen, mission, blackout, overload;
        float exitHold, taskHold, missionDeadline;
        int restored;
        LineRenderer exitRing, taskRing;
        Material rainMaterial, ringMaterial;
        ParticleSystem rain;
        string taskName;
        internal string Modifier => overload ? "GRID OVERLOAD" : rain != null && rain.isEmitting ? "HEAVY RAIN" : "";
        const float Radius = 2.6f;

        bool FindPoint(int salt, out Vector3 result)
        {
            var points = session.Tactical.points;
            var filter = new NavMeshQueryFilter { agentTypeID = session.AgentTypeId, areaMask = NavMesh.AllAreas };
            result = default;
            if (!NavMesh.SamplePosition(player.transform.position, out var start, 5f, filter)) return false;
            var path = new NavMeshPath();
            var rng = new System.Random(unchecked(session.Seed + salt * 1237));
            int offset = rng.Next(Mathf.Max(1, points.Count));
            for (int i = 0; i < points.Count + 16; i++)
            {
                float angle = i * Mathf.PI / 8;
                Vector3 candidate = i < points.Count ? points[(offset + i) % points.Count].position :
                    session.GroundCenter + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 10;
                if (!NavMesh.SamplePosition(candidate, out var hit, 2, filter)) continue;
                if (exitOpen && Vector3.Distance(hit.position, exit) < 7) continue;
                if (!NavMesh.CalculatePath(start.position, hit.position, filter, path) ||
                    path.status != NavMeshPathStatus.PathComplete) continue;
                result = hit.position;
                return true;
            }
            return false;
        }

        void OpenExit()
        {
            if (!FindPoint(19, out exit)) { session.Log("No valid extraction path. Retrying at recovery."); return; }
            exitOpen = true;
            Ring(ref exitRing, exit, HudStyle.Ally);
            Radio("COMMAND", "Extraction available. Your call.", "open");
        }

        void StartMission(int n, bool boss)
        {
            blackout = session.CurrentEvent.Has(WaveEvent.Blackout);
            overload = !blackout && !boss && n % 4 == 0;
            bool storm = !boss && n % 4 == 2;
            if (storm) Rain();
            if (boss || (!blackout && !overload && !storm && n % 4 != 1)) return;
            if (!FindPoint(n + 40, out beacon)) return;
            mission = true;
            taskName = blackout ? "RESTORE POWER" : overload ? "CLEAR OVERLOAD" : "DISTRESS SIGNAL";
            missionDeadline = Time.time + (session.Pressure > .65f ? 30 : 42);
            Ring(ref taskRing, beacon, HudStyle.Amber);
        }

        internal void MissionBriefing()
        {
            if (!mission) return;
            if (overload) DynamicBlackoutSystem.Instance?.SetWaveEventBlackout(true, .32f);
            if (blackout || overload) Radio("COMMAND", "The grid is failing. Restore power.", "grid");
            else Radio("COMMAND", "Distress signal detected.", "signal");
        }

        void EndMission()
        {
            if (rain != null) rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (overload || blackout) DynamicBlackoutSystem.Instance?.SetWaveEventBlackout(false, 1);
            if (taskRing != null) taskRing.enabled = false;
            mission = overload = blackout = false;
            taskHold = 0;
        }

        void Ring(ref LineRenderer ring, Vector3 p, Color color)
        {
            if (ring == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) return;
                if (ringMaterial == null) ringMaterial = new Material(shader);
                ring = new GameObject("Recovery perimeter").AddComponent<LineRenderer>();
                ring.transform.SetParent(transform, false);
                ring.sharedMaterial = ringMaterial;
                ring.positionCount = 64;
                ring.loop = true;
                ring.widthMultiplier = .085f;
                ring.startColor = ring.endColor = color;
            }
            for (int i = 0; i < 64; i++)
            {
                float a = i * Mathf.PI / 32;
                ring.SetPosition(i, p + new Vector3(Radius * Mathf.Cos(a), .13f, Radius * Mathf.Sin(a)));
            }
            ring.enabled = true;
        }

        void UpdateMission(Keyboard keys)
        {
            if (rain != null && rain.isPlaying) rain.transform.position = player.transform.position + Vector3.up * 10;
            bool nearExit = exitOpen && Vector3.Distance(player.transform.position, exit) <= Radius;
            bool nearTask = mission && Vector3.Distance(player.transform.position, beacon) <= Radius;
            bool input = motor.InputEnabled && keys != null;
            AdvanceInteraction(input && nearExit && keys.xKey.isPressed, input && nearTask && keys.tKey.isPressed, Time.deltaTime);
            if (mission && Time.time >= missionDeadline)
            {
                mission = false;
                if (taskRing != null) taskRing.enabled = false;
                Alert(Endless ? "Signal lost. Stay alive." : "Signal lost. Maintain grid defense.");
            }
        }

        void AdvanceInteraction(bool extracting, bool servicing, float dt)
        {
            exitHold = extracting ? exitHold + dt : 0;
            taskHold = servicing ? taskHold + dt : 0;
            if (exitOpen && exitHold >= 3f) { wave.Extract(); return; }
            if (!mission || taskHold < 1.5f) return;
            mission = false;
            if (taskRing != null) taskRing.enabled = false;
            if (blackout || overload) DynamicBlackoutSystem.Instance?.SetWaveEventBlackout(false, 1);
            session.Generator?.Repair(100 * RepairBonus);
            player.Heal(25);
            restored++;
            if (Endless) Earn(300);
            Medal(blackout || overload ? "BLACKOUT" : "SIGNAL RECOVERED");
            Alert(Endless ? "Relay online. +300 points  +25 HP" : "Relay online. Grid repaired. +25 HP");
        }

        void Rain()
        {
            if (rain == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) return;
                rain = new GameObject("Storm").AddComponent<ParticleSystem>();
                rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                rain.transform.SetParent(transform, false);
                rain.transform.rotation = Quaternion.Euler(90,0,0);
                var main = rain.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = .75f;
                main.startSpeed = 18;
                main.startSize = .022f;
                main.startColor = new Color(.65f,.8f,1,.35f);
                main.maxParticles = 900;
                var shape = rain.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(22,22,.1f);
                var emission = rain.emission;
                emission.rateOverTime = 1100;
                var renderer = rain.GetComponent<ParticleSystemRenderer>();
                var city = PCG.PcgSession.Instance != null ? PCG.PcgSession.Instance.City : null;
                rainMaterial = city != null ? new Material(city.rain.GetComponent<ParticleSystemRenderer>().sharedMaterial) : new Material(shader);
                renderer.sharedMaterial = rainMaterial;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 12;
                renderer.velocityScale = .008f;
            }
            rain.transform.position = player.transform.position + Vector3.up * 10;
            rain.Play();
        }

        AudioSource pulse, voice, chime;
        AudioClip buyOkClip, buyDenyClip;
        float pulseBaseVolume;
        float voiceBaseVolume = .78f;
        void SetupAudio()
        {
            pulse = gameObject.AddComponent<AudioSource>();
            voice = gameObject.AddComponent<AudioSource>();
            chime = gameObject.AddComponent<AudioSource>();
            pulse.playOnAwake = false;
            voice.playOnAwake = false;
            chime.playOnAwake = false;
            voice.spatialBlend = 0f;
            voice.priority = 32;
            chime.spatialBlend = 0f;
            pulse.loop = true;
            pulse.volume = 0;
            pulse.clip = AmbientPulse(4f);
            GameOptions.MarkManagedAudio(pulse);
            GameOptions.MarkManagedAudio(voice);
            GameOptions.MarkManagedAudio(chime);
            GameOptions.OnAudioChanged += SyncSurvivalAudio;
            buyOkClip = Resources.Load<AudioClip>("Audio/UI_Confirm_Lock");
            buyDenyClip = Resources.Load<AudioClip>("Audio/UI_Confirm_Click");
            SyncSurvivalAudio();
            pulse.Play();
        }

        void SyncSurvivalAudio()
        {
            if (pulse != null) pulse.volume = pulseBaseVolume * GameOptions.ActiveMusicVolume;
            if (voice != null) voice.volume = voiceBaseVolume * GameOptions.ActiveSfxVolume;
            if (chime != null) chime.volume = GameOptions.ActiveSfxVolume;
        }

        static AudioClip AmbientPulse(float duration)
        {
            const int rate = 22050;
            float[] buffer = new float[(int)(duration * rate)];
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = (float)i / rate, beat = t % .5f;
                float a = 2 * Mathf.PI * t;
                buffer[i] = .45f * Mathf.Sin(55*a) * Mathf.Exp(-9*beat) + .18f * Mathf.Sin(82*a) * Mathf.Exp(-2*(t%2)) +
                    .12f * Mathf.Sin(a * (t < 2 ? 220 : 196)) * Mathf.Exp(-16*(t%.25f));
            }
            var clip = AudioClip.Create("Outpost signal", buffer.Length, 1, rate, false);
            clip.SetData(buffer, 0);
            return clip;
        }

        void MixAudio()
        {
            float mix = danger || phase == "BOSS" ? 1 : Mathf.Clamp01(wave.EnemiesAlive / 18f);
            pulseBaseVolume = Mathf.MoveTowards(pulseBaseVolume, (.04f + mix * .21f) * (voice.isPlaying ? .35f : 1f), Time.deltaTime * .3f);
            pulse.volume = pulseBaseVolume * GameOptions.ActiveMusicVolume;
            pulse.pitch = Mathf.MoveTowards(pulse.pitch, .76f + mix * .4f, Time.deltaTime * .22f);
        }

        internal void PlayBuySound(bool success)
        {
            if (chime == null) return;
            AudioClip clip = success ? buyOkClip : buyDenyClip;
            if (clip != null)
            {
                chime.volume = GameOptions.ActiveSfxVolume;
                chime.pitch = success ? 1f : 0.68f;
                chime.PlayOneShot(clip, success ? 0.56f : 0.46f);
            }
        }

        internal void Alert(string text) => Radio("OPS", text, null);
        void Radio(string source, string text, string key)
        {
            radioSource = string.IsNullOrEmpty(source) ? "OPS" : source.ToUpperInvariant();
            var radioClip = TacticalRadioAudio.GetProcessed(key, radioSource);
            if (voice != null && radioClip != null)
            {
                voice.Stop();
                voice.clip = radioClip;
                voiceBaseVolume = key != null ? .78f : .46f;
                voice.volume = voiceBaseVolume * GameOptions.ActiveSfxVolume;
                voice.Play();
            }
            nextRadio = Time.time + 6;
            radioMessage = text;
            radioStart = Time.time;
            radioDuration = key != null && radioClip != null ? Mathf.Max(3.6f, radioClip.length + 0.35f) : 3.8f;
            subtitleUntil = Time.time + radioDuration;
            radioVisAlpha = Mathf.Min(radioVisAlpha, 0.25f);
        }
    }
}
