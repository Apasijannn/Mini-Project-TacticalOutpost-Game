using Outpost.Player;
using UnityEngine;

namespace Outpost.Final
{
    internal sealed class ViperMotion
    {
        const string Root = "Character/Viper/";
        readonly MotionSampler sampler;
        readonly AnimationClip alert = MotionSampler.Load(Root + "ViperAlert");
        readonly AnimationClip walk = MotionSampler.Load(Root + "ViperWalk");
        readonly AnimationClip run = MotionSampler.Load(Root + "ViperRun");
        readonly AnimationClip recoil = MotionSampler.Load(Root + "ViperRecoil");
        readonly AnimationClip repair = MotionSampler.Load(Root + "ViperRepair");
        readonly AnimationClip fall = MotionSampler.Load(Root + "ViperFall");

        public ViperMotion(Transform owner) => sampler = new MotionSampler(owner);

        public MotionSampler.Pose Sample(float phase, float breathing, float movement, float kick, float working, float down)
        {
            MotionSampler.Pose pose = default;
            float stride = Mathf.Repeat(phase / (2f * Mathf.PI), 1f);
            float idle = Mathf.Repeat(breathing / (2f * Mathf.PI), 1f);
            float runWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, .92f, movement));
            float upright = (1f - working) * (1f - down);
            sampler.Add(ref pose, alert, idle, (1f - movement) * upright);
            sampler.Add(ref pose, walk, stride, movement * (1f - runWeight) * upright);
            sampler.Add(ref pose, run, stride, movement * runWeight * upright);
            // The clip includes its own return to rest. A second fade erases the impulse
            // when a lower frame rate skips the first key.
            if (kick > 0f) sampler.Add(ref pose, recoil, 1f - kick, upright);
            sampler.Add(ref pose, repair, Mathf.Repeat(idle * 4f, 1f), working * (1f - down));
            sampler.Add(ref pose, fall, down, down);
            return pose;
        }
    }
}
