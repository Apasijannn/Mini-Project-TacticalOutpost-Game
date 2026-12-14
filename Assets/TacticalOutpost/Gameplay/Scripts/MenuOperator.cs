using Outpost.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Outpost.UI
{
    // A portrait of the actual player, rendered independently from the aerial map and manual.
    public sealed class MenuOperator : MonoBehaviour
    {
        internal const int Layer = 29;
        public const float Aspect = 1.4f;
        readonly InsurgentRig rig = new InsurgentRig();
        Transform stage, body, head, prop, leftHand, rightHand;
        MotionSampler sampler;
        AnimationClip idle;
        RenderTexture target;
        Material fabric, grade;
        float elapsed;

        public void Build(GameObject prefab)
        {
            var source = prefab != null ? prefab.GetComponentInChildren<FpsBody>(true) : null;
            var item = source != null && source.manager != null ? System.Array.Find(source.manager.weapons,
                w => w != null && w.kind == WeaponKind.Rifle) : null;
            if (item == null || source.body == null)
            {
                Debug.LogError("The menu requires the industrial player prefab and its world body.", this);
                GetComponent<RawImage>().enabled = false;
                enabled = false;
                return;
            }

            // Copy the two visual subtrees while inactive. No player controller, input or FPS camera.
            stage = new GameObject("Operator studio").transform;
            stage.SetParent(GetComponentInParent<GameMenu>().transform, false);
            stage.localPosition = new Vector3(0, -100, 0);
            stage.gameObject.SetActive(false);
            body = Instantiate(source.body, stage, false);
            body.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            body.gameObject.SetActive(true);
            var copy = Instantiate(item, stage, false);
            prop = copy.transform;
            prop.gameObject.SetActive(true);
            leftHand = copy.gripLeft;
            rightHand = copy.gripRight;
            foreach (var script in stage.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(script);
            foreach (var audio in stage.GetComponentsInChildren<AudioSource>(true)) Destroy(audio);
            foreach (var light in stage.GetComponentsInChildren<Light>(true)) light.enabled = false;
            foreach (var animator in stage.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            foreach (var part in stage.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = Layer;
            foreach (var renderer in stage.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = renderer is MeshRenderer || renderer is SkinnedMeshRenderer;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            }

            var model = body.GetComponentInChildren<SkinnedMeshRenderer>();
            // Only the portrait gets this tighter surface grain. Keep the prefab materials shared in gameplay.
            fabric = new Material(model.sharedMaterial);
            fabric.SetFloat("_BumpScale", .78f);
            fabric.SetFloat("_Smoothness", .68f);
            fabric.SetTexture("_DetailMask", null);
            fabric.SetTexture("_DetailAlbedoMap", null);
            fabric.SetTextureScale("_DetailAlbedoMap", Vector2.one * 4.5f);
            fabric.SetFloat("_DetailNormalMapScale", .52f);
            model.sharedMaterial = fabric;

            head = InsurgentRig.FindDeep(body, "Head_M");
            rig.Init(stage, body);
            sampler = new MotionSampler(stage);
            idle = MotionSampler.Load(WeaponKind.Rifle, "Idle");
            BuildCamera();
            LightAt("Moon", new Vector3(.8f, 2.24f, -.65f), new Color(.56f, .76f, 1f), 6.2f);
            LightAt("Fire", new Vector3(-1.05f, 1.98f, -.24f), new Color(1f, .48f, .15f), 7.4f);
            LightAt("Key", new Vector3(.27f, 2.11f, 1.36f), new Color(.8f, .89f, 1f), 1.4f);
        }

        void BuildCamera()
        {
            var view = new GameObject("Operator camera").AddComponent<Camera>();
            view.transform.SetParent(stage, false);
            view.transform.localPosition = new Vector3(1.12f, 1.54f, 1.84f);
            view.transform.LookAt(stage.TransformPoint(-.02f, 1.45f, .08f));
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.clear;
            view.cullingMask = 1 << Layer;
            view.nearClipPlane = .1f;
            view.farClipPlane = 5f;
            view.fieldOfView = 22.5f;
            view.allowHDR = false;
            var data = view.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = true;
            data.requiresColorTexture = false;
            data.requiresDepthTexture = false;
            int height = Mathf.Clamp(Mathf.RoundToInt(Screen.height * 1.5f), 1440, 2160);
            target = new RenderTexture(Mathf.RoundToInt(height * Aspect), height, 24, RenderTextureFormat.ARGB32)
                { name = "Operator portrait", filterMode = FilterMode.Bilinear };
            view.targetTexture = target;
            var image = GetComponent<RawImage>();
            image.texture = target;
            grade = new Material(Resources.Load<Shader>("OperatorGrade"));
            image.material = grade;
        }

        void LightAt(string name, Vector3 position, Color color, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(stage, false);
            light.transform.localPosition = position;
            light.transform.LookAt(stage.TransformPoint(0, 1.48f, .08f));
            light.type = LightType.Spot;
            light.spotAngle = 68f;
            light.innerSpotAngle = 34f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = .74f;
            light.shadowBias = .04f;
            light.shadowNormalBias = .18f;
            light.shadowNearPlane = .08f;
            light.shadowResolution = LightShadowResolution.High;
            light.range = 3f;
            light.color = color;
            light.intensity = intensity;
            light.cullingMask = 1 << Layer;
        }

        void LateUpdate()
        {
            elapsed += Time.unscaledDeltaTime;
            Pose(elapsed);
        }

        void Pose(float time)
        {
            MotionSampler.Pose pose = default;
            sampler.Add(ref pose, idle, Mathf.Repeat(time / idle.length, 1f));
            float breath = Mathf.Sin(time * 2f * Mathf.PI / idle.length);
            float shift = Mathf.Sin(time * .73f);
            float glance = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.42f, .94f, Mathf.Sin(time * .61f - 1.8f)));

            rig.ResetUpperBody();
            rig.ApplyTorsoStance(15f + shift * 2f, 8f + breath * .85f, 0, 5f - breath - glance * 3);
            body.localPosition = new Vector3(.014f * shift, -.035f, 0) + pose.shoulder * 1.8f;
            head.rotation = Quaternion.AngleAxis(-10f + 18f * glance + 2f * shift, stage.up) * head.rotation;

            prop.SetLocalPositionAndRotation(
                new Vector3(.05f + shift * .016f, 1.255f + breath * .007f, .245f) + pose.position * 2,
                Quaternion.Euler(new Vector3(33f - breath, -33f + shift * 2, -8f) + pose.euler * 2));
            rig.SolveRightArm(rightHand, HandGripPose.RifleRight, rightHand.position);
            rig.PoseSupportHand(leftHand, HandGripPose.RifleLeft, leftHand.position);
        }

        System.Collections.IEnumerator Start()
        {
            // Wait for the cloned behaviours to be destroyed before activating the model.
            yield return null;
            stage.gameObject.SetActive(true);
        }

        void OnEnable()
        {
            if (stage != null) stage.gameObject.SetActive(true);
        }

        void OnDisable()
        {
            if (stage != null) stage.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (stage != null) Destroy(stage.gameObject);
            if (target != null) Destroy(target);
            if (fabric != null) Destroy(fabric);
            if (grade != null) Destroy(grade);
        }
    }
}
