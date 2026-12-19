using System.Collections.Generic;
using UnityEngine;

namespace Outpost.Player
{
    /// <summary>
    /// Solver IK anatomi bersama untuk model Insurgent (dipakai Player FpsBody dan NPC AllyBody):
    /// - Blading tubuh atas (Spine/Chest) + kompensasi Neck/Head agar bahu membentuk saku popor alami
    /// - Protraksi Scapula (tulang selangka) ringan
    /// - Two-Bone IK lengan dengan arah siku keluar yang benar (L = -right, R = +right) & hinge-plane konsisten
    /// - Orientasi telapak dan posisi pergelangan dikalibrasi terhadap GripL/GripR
    /// - Distribusi twist lengan bawah ke tulang ElbowPart1 agar pergelangan tidak terpelintir (anti candy-wrapper)
    /// - Koreksi tiga ruas tiap jari dari bind pose Insurgent
    /// </summary>
    public sealed class InsurgentRig
    {
        sealed class ArmChain
        {
            public Transform scapula, sh, shPart1, el, elPart1, wr, cuff;
            public Quaternion scapulaRest, shRest, elRest, wrRest;
            public float la, lb, outwardSign;
            public Vector3 localForward, localPalm, wristOffset;
            public Quaternion inverseHandBasis;
            public HandGripPose heldPose;
            public Vector3 restBendNormalInSh;
            public Vector3 sampledPole, sampledWrist;
            public Vector3 restPalmInElbow;
            public FingerChain index, middle, ring, pinky, thumb;
        }

        readonly struct FingerChain
        {
            readonly Transform first, second, third;
            public Transform Knuckle => first;
            readonly Quaternion firstRest, secondRest, thirdRest;
            readonly Vector3 firstOffset;

            public FingerChain(Transform wrist, string finger, string side)
            {
                first = FindDeep(wrist, finger + "Finger1_" + side);
                second = first != null ? FindDeep(first, finger + "Finger2_" + side) : null;
                third = second != null ? FindDeep(second, finger + "Finger3_" + side) : null;
                firstOffset = first != null ? first.localPosition : Vector3.zero;
                firstRest = first != null ? first.localRotation : Quaternion.identity;
                secondRest = second != null ? second.localRotation : Quaternion.identity;
                thirdRest = third != null ? third.localRotation : Quaternion.identity;
            }

            public void Apply(in FingerPose pose, in FingerPose carry, float grip, float hold, float? opposition = null)
            {
                if (third == null) return;
                Quaternion baseRotation = firstRest * Blend(pose.proximal, carry.proximal, grip, hold);
                if (opposition.HasValue)
                {
                    // This rig parents the thumb directly to the wrist. Swing its
                    // bind offset and orientation together as one rigid palm segment.
                    Quaternion pivot = Quaternion.AngleAxis(opposition.Value, Vector3.forward);
                    first.SetLocalPositionAndRotation(pivot * firstOffset, pivot * baseRotation);
                }
                else first.localRotation = baseRotation;
                second.localRotation = secondRest * Blend(pose.middle, carry.middle, grip, hold);
                third.localRotation = thirdRest * Blend(pose.distal, carry.distal, grip, hold);
            }

            static Quaternion Blend(Quaternion delta, Quaternion carry, float grip, float hold)
            {
                if (hold > 0f) delta = Quaternion.Slerp(delta, carry, hold);
                return grip >= 1f ? delta : Quaternion.Slerp(Quaternion.identity, delta, grip);
            }

            public void Reset()
            {
                if (third == null) return;
                first.SetLocalPositionAndRotation(firstOffset, firstRest);
                second.localRotation = secondRest;
                third.localRotation = thirdRest;
            }
        }

        sealed class LegChain
        {
            public Transform hip, knee, ankle, toes;
            public Quaternion hipRest, kneeRest, ankleRest, toesRest;
            public float la, lb, sideSign, ankleH, fwdOff, restLat, restFrw, restToePitch;
        }

        readonly ArmChain armL = new ArmChain(), armR = new ArmChain();
        // Re-target the sampled elbows to the live weapon. Preserve the authored
        // bend plane while the grip is close and use the camera pole at steep pitches.
        internal void PrepareGripCorrection()
        {
            PrepareGrip(armL);
            PrepareGrip(armR);
        }

        static void PrepareGrip(ArmChain arm)
        {
            var pole = Vector3.ProjectOnPlane(arm.el.position - arm.sh.position, arm.wr.position - arm.sh.position);
            var wrist = arm.wr.position;
            ResetArm(arm);
            arm.sampledPole = pole.normalized;
            arm.sampledWrist = wrist;
            arm.heldPose = null;
        }
        readonly LegChain legL = new LegChain(), legR = new LegChain();
        Transform rootPelvis, spine1, spine2, chest, neck, head;
        Quaternion rootPelvisRest, spine1Rest, spine2Rest, chestRest, neckRest, headRest;
        Vector3 headRestInBody;
        Transform root, body;
        internal float ViewTilt { get; set; }
        Animator gait;
        float clipWeight;
        static RuntimeAnimatorController gaitController;
        static readonly int SpeedParam = Animator.StringToHash("Speed");
        public bool Ready { get; private set; }

        internal void EnableLocomotion()
        {
            if (!Ready || !Application.isPlaying || gait != null) return;
            if (gaitController == null)
                gaitController = Resources.Load<RuntimeAnimatorController>("Character/InsurgentLocomotion");
            if (gaitController == null)
            {
                Debug.LogError("Insurgent locomotion controller is missing.", body);
                return;
            }

            gait = body.GetComponent<Animator>();
            if (gait == null) gait = body.gameObject.AddComponent<Animator>();
            // The clips were retargeted in the Editor and bind only the leg rotations.
            // The controller/NavMesh still owns position, and LateUpdate still owns the hands.
            gait.applyRootMotion = false;
            gait.avatar = null;
            gait.runtimeAnimatorController = gaitController;
            gait.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            gait.enabled = true;
        }

        internal void DriveLocomotion(Vector3 velocity, bool uprightOnGround, float dt)
        {
            if (gait == null || dt <= 0f) return;
            float speed = velocity.magnitude;
            float forward = speed > 0.01f ? Vector3.Dot(velocity, root.forward) / speed : 0f;
            // Standard UAL clips run forward. Retain grounded directional IK for lateral/backward,
            // crouch and air movement rather than rotating the model or skating sideways.
            float weight = uprightOnGround ? Mathf.InverseLerp(0.25f, 1.5f, speed) * Mathf.InverseLerp(0.45f, 0.93f, forward) : 0f;
            clipWeight = Mathf.MoveTowards(clipWeight, weight, dt * 9f);
            gait.SetFloat(SpeedParam, speed, 0.10f, dt);
        }

        public static Transform FindDeep(Transform t, string name)
        {
            if (t == null) return null;
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }

        public bool Init(Transform rootTransform, Transform bodyTransform, float armScale = 1f)
        {
            if (Ready) return true;
            if (rootTransform == null || bodyTransform == null) return false;
            root = rootTransform;
            body = bodyTransform;

            rootPelvis = FindDeep(body, "Root_M");
            spine1 = FindDeep(body, "Spine1_M");
            spine2 = FindDeep(body, "Spine2_M");
            chest = FindDeep(body, "Chest_M");
            neck = FindDeep(body, "Neck_M");
            head = FindDeep(body, "Head_M");
            if (rootPelvis != null) rootPelvisRest = rootPelvis.localRotation;
            if (spine1 != null) spine1Rest = spine1.localRotation;
            if (spine2 != null) spine2Rest = spine2.localRotation;
            if (chest != null) chestRest = chest.localRotation;
            if (neck != null) neckRest = neck.localRotation;
            if (head != null)
            {
                headRest = head.localRotation;
                headRestInBody = body.InverseTransformPoint(head.position);
            }

            // L = sisi kiri (-root.right), R = sisi kanan (+root.right)
            SetupArm(armL, "L", -1f, armScale);
            SetupArm(armR, "R", +1f, armScale);
            SetupLeg(legL, "L", -1f);
            SetupLeg(legR, "R", +1f);
            Ready = armL.sh != null && armR.sh != null;
            return Ready;
        }

        void SetupArm(ArmChain a, string s, float outwardSign, float armScale)
        {
            a.outwardSign = outwardSign;
            a.scapula = FindDeep(body, "Scapula_" + s);
            a.sh = FindDeep(body, "Shoulder_" + s);
            a.shPart1 = FindDeep(body, "ShoulderPart1_" + s);
            a.el = FindDeep(body, "Elbow_" + s);
            a.elPart1 = FindDeep(body, "ElbowPart1_" + s);
            a.wr = FindDeep(body, "Wrist_" + s);
            a.cuff = FindDeep(body, "Cuff_" + s);
            if (a.sh == null || a.el == null || a.wr == null) { a.sh = null; return; }

            float sc = Mathf.Clamp(armScale, 0.85f, 1.15f);
            a.sh.localScale = Vector3.one * sc;
            a.wr.localScale = Vector3.one / sc;
            if (a.shPart1 != null) a.shPart1.localRotation = Quaternion.identity;
            if (a.elPart1 != null) a.elPart1.localRotation = Quaternion.identity;

            if (a.scapula != null) a.scapulaRest = a.scapula.localRotation;
            a.shRest = a.sh.localRotation;
            a.elRest = a.el.localRotation;
            a.wrRest = a.wr.localRotation;

            a.la = Vector3.Distance(a.sh.position, a.el.position);
            a.lb = Vector3.Distance(a.el.position, a.wr.position);

            a.index = new FingerChain(a.wr, "Index", s);
            a.middle = new FingerChain(a.wr, "Middle", s);
            a.ring = new FingerChain(a.wr, "Ring", s);
            a.pinky = new FingerChain(a.wr, "Pinky", s);
            a.thumb = new FingerChain(a.wr, "Thumb", s);

            // Build the mirrored palm frame from the actual bind-pose knuckles.
            var mid1 = a.middle.Knuckle;
            var idx1 = a.index.Knuckle;
            var pnk1 = a.pinky.Knuckle;
            if (mid1 == null || idx1 == null || pnk1 == null) { a.sh = null; return; }
            a.localForward = a.wr.InverseTransformDirection(mid1.position - a.wr.position).normalized;
            Vector3 radial = a.wr.InverseTransformDirection(idx1.position - pnk1.position);
            a.localPalm = Vector3.Cross(a.localForward, radial).normalized * outwardSign;
            a.inverseHandBasis = Quaternion.Inverse(Quaternion.LookRotation(a.localForward, a.localPalm));

            Vector3 uRest = (a.el.position - a.sh.position).normalized;
            Vector3 lRest = (a.wr.position - a.el.position).normalized;
            Vector3 nRest = Vector3.Cross(uRest, lRest);
            if (nRest.sqrMagnitude < 1e-4f) nRest = Vector3.Cross(uRest, root.forward);
            a.restBendNormalInSh = Quaternion.Inverse(a.sh.rotation) * nRest.normalized;
            a.restPalmInElbow = Quaternion.Inverse(a.el.rotation) * (a.wr.rotation * a.localPalm);
        }

        void SetupLeg(LegChain l, string s, float sideSign)
        {
            l.sideSign = sideSign;
            l.hip = FindDeep(body, "Hip_" + s);
            l.knee = FindDeep(body, "Knee_" + s);
            l.ankle = FindDeep(body, "Ankle_" + s);
            l.toes = FindDeep(body, "Toes_" + s);
            if (l.hip == null || l.knee == null || l.ankle == null) { l.hip = null; return; }
            l.hipRest = l.hip.localRotation;
            l.kneeRest = l.knee.localRotation;
            l.ankleRest = l.ankle.localRotation;
            l.la = Vector3.Distance(l.hip.position, l.knee.position);
            l.lb = Vector3.Distance(l.knee.position, l.ankle.position);
            l.ankleH = Mathf.Max(0.02f, Vector3.Dot(l.ankle.position - body.position, Vector3.up));
            l.fwdOff = Vector3.Dot(l.ankle.position - l.hip.position, root.forward);
            l.restLat = Vector3.Dot(l.hip.position - body.position, root.right);
            l.restFrw = Vector3.Dot(l.ankle.position - body.position, root.forward);
            if (l.toes != null)
            {
                l.toesRest = l.toes.localRotation;
                Vector3 td = (l.toes.position - l.ankle.position).normalized;
                l.restToePitch = Mathf.Atan2(-Vector3.Dot(td, root.up), Mathf.Max(0.01f, Vector3.Dot(td, root.forward))) * Mathf.Rad2Deg;
            }
            else l.restToePitch = 28f;
        }

        public void ResetAllToRest()
        {
            ResetUpperBody();
            ResetFingers(armL);
            ResetFingers(armR);
            ResetLeg(legL);
            ResetLeg(legR);
        }

        static void ResetLeg(LegChain leg)
        {
            if (leg.hip == null) return;
            leg.hip.localRotation = leg.hipRest;
            leg.knee.localRotation = leg.kneeRest;
            leg.ankle.localRotation = leg.ankleRest;
            if (leg.toes != null) leg.toes.localRotation = leg.toesRest;
        }

        public void ResetUpperBody()
        {
            if (rootPelvis != null) rootPelvis.localRotation = rootPelvisRest;
            if (spine1 != null) spine1.localRotation = spine1Rest;
            if (spine2 != null) spine2.localRotation = spine2Rest;
            if (chest != null) chest.localRotation = chestRest;
            if (neck != null) neck.localRotation = neckRest;
            if (head != null) head.localRotation = headRest;
            ResetArm(armL);
            ResetArm(armR);
        }

        static void ResetArm(ArmChain a)
        {
            if (a.sh == null) return;
            a.sampledPole = Vector3.zero;
            if (a.scapula != null) a.scapula.localRotation = a.scapulaRest;
            a.sh.localRotation = a.shRest;
            if (a.shPart1 != null) a.shPart1.localRotation = Quaternion.identity;
            a.el.localRotation = a.elRest;
            if (a.elPart1 != null) a.elPart1.localRotation = Quaternion.identity;
            a.wr.localRotation = a.wrRest;
            if (a.cuff) a.cuff.localRotation = a.wrRest;
        }

        static void ResetFingers(ArmChain a)
        {
            a.heldPose = null;
            a.index.Reset();
            a.middle.Reset();
            a.ring.Reset();
            a.pinky.Reset();
            a.thumb.Reset();
        }

        /// <summary>
        /// Postur tubuh atas taktis dunia asli (nose-over-toes):
        /// - Torso condong maju agresif (~13-16°) menahan recoil + blading ringan
        /// - Leher sedikit mengikuti condong ke depan sementara kepala terangkat lurus ke target (dagu sedikit masuk ke bahu)
        /// - Saat ADS rifle, kepala miring ke kanan (cheek weld) menempel popor.
        /// </summary>
        public void ApplyTorsoStance(float bladeYawDeg, float leanPitchDeg, float cheekRollDeg = 0f, float headPitchDeg = 0f)
        {
            Vector3 up = root.up;
            Vector3 right = root.right;
            Vector3 fwd = root.forward;
            float lean = Mathf.Clamp(leanPitchDeg, -10f, 24f);

            // Condong maju mulai dari pinggul (Root_M hip-hinge) hingga dada agar garis tubuh & baju miring utuh seperti foto 2, 5, 7, 8
            if (rootPelvis != null) rootPelvis.rotation = Quaternion.AngleAxis(bladeYawDeg * 0.22f, up) * Quaternion.AngleAxis(lean * 0.40f, right) * rootPelvis.rotation;
            if (spine1 != null) spine1.rotation = Quaternion.AngleAxis(bladeYawDeg * 0.24f, up) * Quaternion.AngleAxis(lean * 0.24f, right) * spine1.rotation;
            if (spine2 != null) spine2.rotation = Quaternion.AngleAxis(bladeYawDeg * 0.26f, up) * Quaternion.AngleAxis(lean * 0.20f, right) * spine2.rotation;
            if (chest != null) chest.rotation = Quaternion.AngleAxis(bladeYawDeg * 0.28f, up) * Quaternion.AngleAxis(lean * 0.16f, right) * chest.rotation;

            // Leher ikut sedikit maju (hanya kompensasi 35%), kepala mengangkat sisa 65% agar mata datar ke depan seperti foto referensi 1-8
            if (neck != null)
                neck.rotation = Quaternion.AngleAxis(-bladeYawDeg * 0.42f, up)
                    * Quaternion.AngleAxis(-lean * 0.35f, right)
                    * Quaternion.AngleAxis(-cheekRollDeg * 0.45f, fwd) * neck.rotation;
            if (head != null)
                head.rotation = Quaternion.AngleAxis(-bladeYawDeg * 0.58f, up)
                    * Quaternion.AngleAxis(-lean * 0.65f + headPitchDeg, right)
                    * Quaternion.AngleAxis(-cheekRollDeg * 0.55f, fwd) * head.rotation;
        }

        /// <summary>Hitung pergeseran kepala akibat torso condong maju agar body bisa dijaga tetap di belakang kamera FPS tanpa clipping dahi.</summary>
        public Vector3 HeadLeanDeltaInBody()
        {
            if (head == null || body == null) return Vector3.zero;
            return body.InverseTransformPoint(head.position) - headRestInBody;
        }

        public void SolveRightArm(Transform grip, HandGripPose pose, Vector3 fallbackTarget)
        {
            SolveArm(armR, grip, pose, fallbackTarget);
        }

        internal void PoseRightHand(Transform grip, HandGripPose pose, Vector3 fallbackTarget, float release = 0f)
        {
            SolveArm(armR, grip, pose, fallbackTarget, default, 0f, release, 0f);
        }

        internal void PoseSupportHand(Transform grip, HandGripPose pose, Vector3 rest, Vector3 reach = default,
            float reachWeight = 0f, float release = 0f, float carry = 0f)
        {
            SolveArm(armL, grip, pose, rest, reach, reachWeight, release, carry);
        }

        Quaternion OpenWrist(ArmChain arm)
        {
            Vector3 fwd = (root.forward * 0.35f - root.up).normalized;
            return Quaternion.LookRotation(fwd, -root.right * arm.outwardSign) * arm.inverseHandBasis;
        }

        void SolveArm(ArmChain a, Transform grip, HandGripPose pose, Vector3 fallbackTarget,
            Vector3 actionTarget = default, float actionWeight = 0f, float release = 0f, float carry = 0f)
        {
            if (a.sh == null) return;

            Vector3 wristTarget;
            Quaternion desiredWristWorld;
            bool hasGrip = grip != null;

            if (hasGrip)
            {
                var frame = pose.palmFrame;
                a.wristOffset = pose.wristOffset;
                if (carry > 0f)
                {
                    frame = Quaternion.Slerp(frame, HandGripPose.Magazine.palmFrame, carry);
                    a.wristOffset = Vector3.Lerp(a.wristOffset, HandGripPose.Magazine.wristOffset, carry);
                }
                desiredWristWorld = grip.rotation * frame * a.inverseHandBasis;
                wristTarget = grip.position + grip.rotation * a.wristOffset;
            }
            else
            {
                wristTarget = fallbackTarget;
                desiredWristWorld = OpenWrist(a);
            }
            if (actionWeight > 0f)
            {
                wristTarget = Vector3.Lerp(wristTarget, actionTarget, actionWeight);
                desiredWristWorld = Quaternion.Slerp(desiredWristWorld, OpenWrist(a), actionWeight);
            }

            // Bring the shoulder forward before clamping the arm. Never scale the forearm or fingers.
            if (a.scapula != null && hasGrip) PositionShoulder(a, pose, wristTarget);

            // 2) Two-Bone IK (Shoulder -> Elbow -> Wrist) dengan pole siku keluar yang benar
            Vector3 S = a.sh.position;
            Vector3 d = wristTarget - S;
            float dist = Mathf.Clamp(d.magnitude, Mathf.Abs(a.la - a.lb) + 0.03f, a.la + a.lb - 0.008f);
            Vector3 dir = d.sqrMagnitude > 1e-6f ? d.normalized : root.forward;
            float x = (dist * dist + a.la * a.la - a.lb * a.lb) / (2f * dist);
            float h = Mathf.Sqrt(Mathf.Max(0f, a.la * a.la - x * x));

            Vector3 outward = root.right * a.outwardSign;
            // Keep the elbow outside the torso as the view turns down past the chest.
            Vector3 pole = pose.ElbowGuide(ViewTilt);
            Vector3 poleDir = outward * pole.x + root.up * pole.y + root.forward * pole.z;
            Vector3 perp = poleDir - Vector3.Dot(poleDir, dir) * dir;
            if (perp.sqrMagnitude < 1e-5f) perp = -root.up;
            perp.Normalize();

            // Swivel the elbow towards a straighter wrist without moving the palm.
            // Keep the authored pole dominant near vertical views and during repairs.
            Vector3 handForward = desiredWristWorld * a.localForward;
            Vector3 swivel = Vector3.ProjectOnPlane(handForward, dir);
            float assist = .58f * (1f - Mathf.Abs(ViewTilt)) * (1f - actionWeight);
            perp = (perp - swivel * assist).normalized;

            if (a.sampledPole.sqrMagnitude > .5f)
            {
                float gap = Vector3.Distance(a.sampledWrist, wristTarget);
                var baked = Vector3.ProjectOnPlane(a.sampledPole, dir);
                if (baked.sqrMagnitude > .04f && Vector3.Dot(baked, perp) > -.5f)
                    perp = Vector3.Slerp(perp, baked.normalized, 1 - Mathf.InverseLerp(.02f, .45f, gap));
            }
            Vector3 E = S + dir * x + perp * h;
            Vector3 T = S + dir * dist;
            Vector3 targetUpper = (E - S).normalized;
            Vector3 targetLower = (T - E).normalized;

            // Arahkan lengan atas lalu samakan bidang tekuk siku agar bahu & lengan baju tidak terpuntir
            AimBone(a.sh, a.el, targetUpper);
            Vector3 targetNormal = Vector3.Cross(targetUpper, targetLower);
            if (targetNormal.sqrMagnitude > 1e-4f)
            {
                targetNormal.Normalize();
                Vector3 curNormal = a.sh.rotation * a.restBendNormalInSh;
                curNormal = curNormal - Vector3.Dot(curNormal, targetUpper) * targetUpper;
                if (curNormal.sqrMagnitude > 1e-4f)
                {
                    float twist = Vector3.SignedAngle(curNormal.normalized, targetNormal, targetUpper);
                    a.sh.rotation = Quaternion.AngleAxis(twist, targetUpper) * a.sh.rotation;
                }
            }

            // Tekuk siku murni ke arah pergelangan target
            AimBone(a.el, a.wr, targetLower);

            // Distribute roll along the forearm before applying the final palm frame.
            if (a.elPart1 != null)
            {
                // Undo wrist flexion before measuring roll. Projecting the bent palm
                // directly can reverse its normal and snap the twist bone by 162 degrees.
                Quaternion undoFlex = Quaternion.FromToRotation(handForward, targetLower);
                Vector3 palm = undoFlex * (desiredWristWorld * a.localPalm);
                Vector3 restPalm = Vector3.ProjectOnPlane(a.el.rotation * a.restPalmInElbow, targetLower);
                float twist = Mathf.Clamp(Vector3.SignedAngle(restPalm, palm, targetLower), -135f, 135f);
                // Spread roll across the elbow, twist bone, cuff and wrist. Putting
                // most of it on one blend collapses the middle of the forearm.
                float rollShare = a.cuff ? .40f : .50f;
                a.elPart1.rotation = Quaternion.AngleAxis(twist * rollShare, targetLower) * a.elPart1.rotation;
            }
            a.wr.rotation = desiredWristWorld;
            // A half-angle pivot keeps the cuff round through flexion. It is a sibling of
            // the wrist, so no extra rotation reaches the fingers or changes their contact.
            if (a.cuff) a.cuff.localRotation = Quaternion.Slerp(a.wrRest, a.wr.localRotation, .5f);

            // The locomotion clips only animate legs. Finger locals stay valid until the
            // grip changes, VIPER reaches to repair, or we restore the bind pose for cloning.
            float weight = hasGrip ? (1f - actionWeight) * (1f - release) : 0f;
            bool planted = weight >= 1f && carry == 0f;
            if (planted && a.heldPose == pose) return;
            a.heldPose = planted ? pose : null;
            var magazine = HandGripPose.Magazine;
            a.index.Apply(pose.index, magazine.index, weight, carry);
            a.middle.Apply(pose.middle, magazine.middle, weight, carry);
            a.ring.Apply(pose.ring, magazine.ring, weight, carry);
            a.pinky.Apply(pose.pinky, magazine.pinky, weight, carry);
            float opposition = Mathf.Lerp(pose.thumbOpposition, magazine.thumbOpposition, carry) * weight;
            a.thumb.Apply(pose.thumb, magazine.thumb, weight, carry, opposition);
        }

        void PositionShoulder(ArmChain a, HandGripPose pose, Vector3 target)
        {
            Vector3 clavicle = a.sh.position - a.scapula.position;
            Vector3 toWrist = target - a.scapula.position;
            Vector3 axis = Vector3.Cross(clavicle, toWrist);
            if (axis.sqrMagnitude < 1e-10f) return;

            // Let the elbow fold before advancing the clavicle. A shoulder held
            // forward at short reach forces the forearm across the palm.
            float span = a.la + a.lb;
            float distance = Vector3.Distance(target, a.sh.position);
            float angle = Vector3.Angle(clavicle, toWrist);
            float turn = pose.scapulaProtract < 0f ? pose.scapulaProtract * 70f
                : Mathf.Min(14f, angle * pose.scapulaProtract) * Mathf.InverseLerp(.75f * span, .94f * span, distance);
            if (ViewTilt < 0f && pose.scapulaProtract > 0f)
            {
                // Lift the shoulder with the arm rather than pulling a straight elbow
                // and the sleeve across the lens when the player looks overhead.
                float up = -ViewTilt;
                turn = Mathf.Min(angle, turn + 34f * up * (2f - up));
            }

            // Law of cosines at the clavicle: rotate only as far as needed to retain
            // a slight elbow bend. The remaining distance is clamped by the arm IK.
            float reach = span - 0.009f;
            if (distance > reach)
            {
                float cos = (clavicle.sqrMagnitude + toWrist.sqrMagnitude - reach * reach)
                    / (2f * clavicle.magnitude * toWrist.magnitude);
                float allowed = Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) * Mathf.Rad2Deg;
                turn = Mathf.Max(turn, Mathf.Min(42f, angle - allowed));
            }
            a.scapula.rotation = Quaternion.AngleAxis(turn, axis) * a.scapula.rotation;
        }

        internal void PoseLegs(float phase, float amp, float air, bool sprint, Vector3 velocity, bool useClips, float limp = 0f)
        {
            if (legL.hip == null || legR.hip == null) return;
            float mix = useClips ? clipWeight * (1f - limp) : 0f;
            if (mix >= 1f) return;

            Vector3 travel = velocity.sqrMagnitude > 0.01f ? velocity.normalized : root.forward;
            PoseLeg(legL, phase + Mathf.PI, amp, air, sprint, travel, mix, limp);
            PoseLeg(legR, phase, amp, air, sprint, travel, mix, limp);
        }

        void PoseLeg(LegChain leg, float phase, float amp, float air, bool sprint, Vector3 travel, float mix, float limp)
        {
            var clipHip = mix > 0f ? leg.hip.localRotation : default;
            var clipKnee = mix > 0f ? leg.knee.localRotation : default;
            var clipAnkle = mix > 0f ? leg.ankle.localRotation : default;
            var clipToes = mix > 0f && leg.toes != null ? leg.toes.localRotation : default;
            ResetLeg(leg);
            if (limp >= 1f) return;

            Vector3 right = root.right, fwd = root.forward;
            Vector3 hipOffset = leg.hip.position - root.position;
            Vector3 bodyOffset = body.position - root.position;
            float idle = Mathf.Clamp01(1f - amp * 1.4f) * (1f - air);
            float stanceLat = Vector3.Dot(bodyOffset, right) * 0.55f + leg.restLat + (leg.sideSign < 0f ? -0.055f : 0.075f);
            float stanceFrw = Vector3.Dot(bodyOffset, fwd) + leg.restFrw + (leg.sideSign < 0f ? 0.165f : -0.255f);
            float lat = Mathf.Lerp(Vector3.Dot(hipOffset, right), stanceLat, idle);
            float forward = Mathf.Lerp(Vector3.Dot(hipOffset, fwd) + leg.fwdOff, stanceFrw, idle);

            float sn = Mathf.Sin(phase), cs = Mathf.Cos(phase);
            float step = sn * (sprint ? 0.52f : 0.36f) * amp;
            float liftHeight = sprint ? 0.20f : 0.13f;
            float lift = Mathf.Lerp(Mathf.Max(0f, cs) * liftHeight * amp, 0.16f, air);
            lat += step * Vector3.Dot(travel, right) * (1f - air) * 0.58f;
            // Do not cross the feet during a strafe.
            lat = leg.sideSign * Mathf.Max(0.035f, leg.sideSign * lat);
            forward += Mathf.Lerp(step * Vector3.Dot(travel, fwd), -leg.sideSign * 0.10f, air);
            Vector3 pos = root.position + right * lat + fwd * forward + root.up * (leg.ankleH + lift);
            Vector3 pole = fwd + right * (leg.sideSign > 0f ? 0.18f + 0.16f * idle : -0.18f - 0.08f * idle);
            TwoBoneSimple(leg.hip, leg.knee, leg.ankle, leg.la, leg.lb, pos, pole);

            if (leg.toes != null)
            {
                float swing = Mathf.Lerp(leg.restToePitch + 18f, leg.restToePitch - 14f, (sn + 1f) * 0.5f);
                float pitch = Mathf.Lerp(leg.restToePitch, swing, Mathf.Clamp01(lift / liftHeight));
                Vector3 foot = Quaternion.AngleAxis((leg.sideSign > 0f ? 16f : -5f) * idle, root.up) * fwd;
                AimBone(leg.ankle, leg.toes, Quaternion.AngleAxis(pitch, Vector3.Cross(root.up, foot).normalized) * foot);
                if (mix > 0f) leg.toes.localRotation = Quaternion.Slerp(leg.toesRest, clipToes, mix);
            }

            if (mix > 0f)
            {
                leg.hip.localRotation = Quaternion.Slerp(leg.hip.localRotation, clipHip, mix);
                leg.knee.localRotation = Quaternion.Slerp(leg.knee.localRotation, clipKnee, mix);
                leg.ankle.localRotation = Quaternion.Slerp(leg.ankle.localRotation, clipAnkle, mix);
            }
            if (limp > 0f)
            {
                leg.hip.localRotation = Quaternion.Slerp(leg.hip.localRotation, leg.hipRest, limp);
                leg.knee.localRotation = Quaternion.Slerp(leg.knee.localRotation, leg.kneeRest, limp);
                leg.ankle.localRotation = Quaternion.Slerp(leg.ankle.localRotation, leg.ankleRest, limp);
            }
        }

        /// <summary>
        /// Blends VIPER smoothly from combat stance into a natural grounded downed posture:
        /// head resting sideways, torso slumped, left arm sprawled on the asphalt, right arm
        /// bent across ribs, and asymmetrical bent knees instead of a stiff mannequin board.
        /// </summary>
        internal void PoseDowned(float weight)
        {
            weight = Mathf.Clamp01(weight);
            if (!Ready || body == null || weight <= 0.0001f) return;

            Vector3 bRight = body.right;
            Vector3 bUp = body.up;
            Vector3 bFwd = body.forward;

            // Save standing pose before authoring the downed target so transitions (collapse & revive) are seamless.
            Quaternion sSpine1 = spine1 != null ? spine1.localRotation : Quaternion.identity;
            Quaternion sSpine2 = spine2 != null ? spine2.localRotation : Quaternion.identity;
            Quaternion sChest = chest != null ? chest.localRotation : Quaternion.identity;
            Quaternion sNeck = neck != null ? neck.localRotation : Quaternion.identity;
            Quaternion sHead = head != null ? head.localRotation : Quaternion.identity;

            if (spine1 != null) spine1.localRotation = spine1Rest;
            if (spine2 != null) spine2.localRotation = spine2Rest;
            if (chest != null) chest.localRotation = chestRest;
            if (neck != null) neck.localRotation = neckRest;
            if (head != null) head.localRotation = headRest;

            // Gentle organic spine slump & head resting turned sideways on the pavement.
            if (spine1 != null) spine1.rotation = Quaternion.AngleAxis(-4f, bUp) * Quaternion.AngleAxis(4f, bRight) * spine1.rotation;
            if (spine2 != null) spine2.rotation = Quaternion.AngleAxis(-5f, bUp) * Quaternion.AngleAxis(5f, bRight) * spine2.rotation;
            if (chest != null) chest.rotation = Quaternion.AngleAxis(-4f, bUp) * Quaternion.AngleAxis(3f, bRight) * chest.rotation;
            if (neck != null) neck.rotation = Quaternion.AngleAxis(16f, bUp) * Quaternion.AngleAxis(8f, bFwd) * Quaternion.AngleAxis(-6f, bRight) * neck.rotation;
            if (head != null) head.rotation = Quaternion.AngleAxis(26f, bUp) * Quaternion.AngleAxis(12f, bFwd) * Quaternion.AngleAxis(-10f, bRight) * head.rotation;

            if (spine1 != null) spine1.localRotation = Quaternion.Slerp(sSpine1, spine1.localRotation, weight);
            if (spine2 != null) spine2.localRotation = Quaternion.Slerp(sSpine2, spine2.localRotation, weight);
            if (chest != null) chest.localRotation = Quaternion.Slerp(sChest, chest.localRotation, weight);
            if (neck != null) neck.localRotation = Quaternion.Slerp(sNeck, neck.localRotation, weight);
            if (head != null) head.localRotation = Quaternion.Slerp(sHead, head.localRotation, weight);

            // Left arm: sprawled loosely outward onto the asphalt beside left hip.
            if (armL.sh != null)
            {
                float reachL = armL.la + armL.lb;
                Vector3 targetL = armL.sh.position - bRight * (reachL * 0.56f) - bUp * (reachL * 0.62f) - bFwd * 0.04f;
                Vector3 poleL = (-bRight * 0.85f - bFwd * 0.45f - bUp * 0.25f).normalized;
                Vector3 palmL = (bFwd * 0.82f + bRight * 0.38f).normalized;
                PoseDownedArm(armL, targetL, poleL, palmL, weight);
            }

            // Right arm: bent softly across lower chest/ribs, elbow resting out-back on the asphalt.
            if (armR.sh != null)
            {
                Vector3 chestCenter = chest != null ? chest.position : (armR.sh.position - bRight * 0.16f);
                Vector3 targetR = chestCenter - bUp * 0.16f + bRight * 0.04f + bFwd * 0.16f;
                Vector3 poleR = (bRight * 0.88f - bFwd * 0.55f - bUp * 0.15f).normalized;
                Vector3 palmR = (-bFwd * 0.85f - bRight * 0.35f).normalized;
                PoseDownedArm(armR, targetR, poleR, palmR, weight);
            }

            // Asymmetrical relaxed bent knees (never stiff straight mannequin legs).
            if (legL.hip != null)
            {
                float reachL = legL.la + legL.lb;
                Vector3 ankleL = legL.hip.position - bUp * (reachL * 0.78f) - bRight * 0.22f - bFwd * 0.02f;
                Vector3 poleL = (bFwd * 0.82f - bRight * 0.58f).normalized;
                Vector3 toeDirL = (bFwd * 0.42f - bUp * 0.82f - bRight * 0.38f).normalized;
                PoseDownedLeg(legL, ankleL, poleL, toeDirL, weight);
            }
            if (legR.hip != null)
            {
                float reachR = legR.la + legR.lb;
                Vector3 ankleR = legR.hip.position - bUp * (reachR * 0.92f) + bRight * 0.20f - bFwd * 0.03f;
                Vector3 poleR = (bFwd * 0.56f + bRight * 0.82f).normalized;
                Vector3 toeDirR = (bFwd * 0.32f - bUp * 0.80f + bRight * 0.50f).normalized;
                PoseDownedLeg(legR, ankleR, poleR, toeDirR, weight);
            }
        }

        void PoseDownedArm(ArmChain a, Vector3 wristTarget, Vector3 poleDir, Vector3 palmDir, float weight)
        {
            Quaternion sScap = a.scapula != null ? a.scapula.localRotation : Quaternion.identity;
            Quaternion sSh = a.sh.localRotation;
            Quaternion sEl = a.el.localRotation;
            Quaternion sElP1 = a.elPart1 != null ? a.elPart1.localRotation : Quaternion.identity;
            Quaternion sWr = a.wr.localRotation;

            ResetArm(a);

            Vector3 S = a.sh.position;
            Vector3 d = wristTarget - S;
            float dist = Mathf.Clamp(d.magnitude, Mathf.Abs(a.la - a.lb) + 0.03f, a.la + a.lb - 0.01f);
            Vector3 dir = d.sqrMagnitude > 1e-6f ? d.normalized : -body.up;
            float x = (dist * dist + a.la * a.la - a.lb * a.lb) / (2f * dist);
            float h = Mathf.Sqrt(Mathf.Max(0f, a.la * a.la - x * x));
            Vector3 perp = poleDir - Vector3.Dot(poleDir, dir) * dir;
            if (perp.sqrMagnitude < 1e-5f) perp = body.right * a.outwardSign;
            perp.Normalize();

            Vector3 E = S + dir * x + perp * h;
            Vector3 T = S + dir * dist;
            Vector3 upper = (E - S).normalized;
            Vector3 lower = (T - E).normalized;

            AimBone(a.sh, a.el, upper);
            Vector3 targetNormal = Vector3.Cross(upper, lower);
            if (targetNormal.sqrMagnitude > 1e-4f)
            {
                targetNormal.Normalize();
                Vector3 curNormal = a.sh.rotation * a.restBendNormalInSh;
                curNormal -= Vector3.Dot(curNormal, upper) * upper;
                if (curNormal.sqrMagnitude > 1e-4f)
                    a.sh.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(curNormal.normalized, targetNormal, upper), upper) * a.sh.rotation;
            }
            AimBone(a.el, a.wr, lower);

            Vector3 orthoPalm = Vector3.ProjectOnPlane(palmDir, lower);
            if (orthoPalm.sqrMagnitude < 1e-4f) orthoPalm = body.forward;
            Quaternion desiredWrist = Quaternion.LookRotation(lower, orthoPalm.normalized) * a.inverseHandBasis;
            if (a.elPart1 != null)
            {
                Vector3 restPalm = Vector3.ProjectOnPlane(a.el.rotation * a.restPalmInElbow, lower);
                float twist = Mathf.Clamp(Vector3.SignedAngle(restPalm, orthoPalm.normalized, lower), -110f, 110f);
                a.elPart1.rotation = Quaternion.AngleAxis(twist * 0.45f, lower) * a.elPart1.rotation;
            }
            a.wr.rotation = desiredWrist;

            if (a.scapula != null) a.scapula.localRotation = Quaternion.Slerp(sScap, a.scapula.localRotation, weight);
            a.sh.localRotation = Quaternion.Slerp(sSh, a.sh.localRotation, weight);
            a.el.localRotation = Quaternion.Slerp(sEl, a.el.localRotation, weight);
            if (a.elPart1 != null) a.elPart1.localRotation = Quaternion.Slerp(sElP1, a.elPart1.localRotation, weight);
            a.wr.localRotation = Quaternion.Slerp(sWr, a.wr.localRotation, weight);
            if (a.cuff) a.cuff.localRotation = Quaternion.Slerp(a.wrRest, a.wr.localRotation, 0.5f);

            // Softly relax fingers from tight weapon grip into natural loose curl when downed.
            if (weight > 0.25f)
            {
                var pose = HandGripPose.GrenadeLeftAim;
                float curl = Mathf.Lerp(1f, 0.52f, weight);
                a.heldPose = null;
                a.index.Apply(pose.index, pose.index, curl, 0f);
                a.middle.Apply(pose.middle, pose.middle, curl, 0f);
                a.ring.Apply(pose.ring, pose.ring, curl, 0f);
                a.pinky.Apply(pose.pinky, pose.pinky, curl, 0f);
                a.thumb.Apply(pose.thumb, pose.thumb, curl, 0f, pose.thumbOpposition * curl);
            }
        }

        void PoseDownedLeg(LegChain leg, Vector3 ankleTarget, Vector3 kneePole, Vector3 toeDir, float weight)
        {
            Quaternion sHip = leg.hip.localRotation;
            Quaternion sKnee = leg.knee.localRotation;
            Quaternion sAnkle = leg.ankle.localRotation;
            Quaternion sToes = leg.toes != null ? leg.toes.localRotation : Quaternion.identity;

            ResetLeg(leg);
            TwoBoneSimple(leg.hip, leg.knee, leg.ankle, leg.la, leg.lb, ankleTarget, kneePole);
            if (leg.toes != null) AimBone(leg.ankle, leg.toes, toeDir);

            leg.hip.localRotation = Quaternion.Slerp(sHip, leg.hip.localRotation, weight);
            leg.knee.localRotation = Quaternion.Slerp(sKnee, leg.knee.localRotation, weight);
            leg.ankle.localRotation = Quaternion.Slerp(sAnkle, leg.ankle.localRotation, weight);
            if (leg.toes != null) leg.toes.localRotation = Quaternion.Slerp(sToes, leg.toes.localRotation, weight);
        }

        public string ReachReport(Transform gripL, Transform gripR)
        {
            if (!Ready) return "not ready";
            string r = "";
            foreach (var pair in new[] { new KeyValuePair<ArmChain, Transform>(armL, gripL), new KeyValuePair<ArmChain, Transform>(armR, gripR) })
            {
                var a = pair.Key;
                var g = pair.Value;
                string tag = a == armL ? "L" : "R";
                r += tag + " reach " + (a.la + a.lb).ToString("F3") + " sh " + a.sh.position.ToString("F2");
                if (g != null)
                {
                    Vector3 wristTarget = g.position + g.rotation * a.wristOffset;
                    r += " dist " + Vector3.Distance(a.sh.position, g.position).ToString("F3")
                       + " wristMiss " + Vector3.Distance(a.wr.position, wristTarget).ToString("F3");
                }
                r += " | ";
            }
            return r;
        }

        static void TwoBoneSimple(Transform sh, Transform el, Transform wr, float la, float lb, Vector3 target, Vector3 poleDir)
        {
            Vector3 S = sh.position;
            Vector3 d = target - S;
            float dist = Mathf.Clamp(d.magnitude, Mathf.Abs(la - lb) + 0.02f, la + lb - 0.004f);
            Vector3 dir = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.down;
            float x = (dist * dist + la * la - lb * lb) / (2f * dist);
            float h = Mathf.Sqrt(Mathf.Max(0f, la * la - x * x));
            Vector3 perp = poleDir - Vector3.Dot(poleDir, dir) * dir;
            if (perp.sqrMagnitude < 1e-5f) perp = Vector3.forward;
            perp.Normalize();
            Vector3 E = S + dir * x + perp * h;
            Vector3 T = S + dir * dist;
            AimBone(sh, el, E - S);
            AimBone(el, wr, T - E);
        }

        static void AimBone(Transform bone, Transform child, Vector3 worldDir)
        {
            if (bone == null || child == null || worldDir.sqrMagnitude < 1e-6f) return;
            Vector3 cur = (child.position - bone.position).normalized;
            if (cur.sqrMagnitude < 1e-6f) return;
            bone.rotation = Quaternion.FromToRotation(cur, worldDir.normalized) * bone.rotation;
        }
    }

    /// <summary>
    /// Badan player (model Insurgent) terlihat dari kamera orang pertama dan 360°:
    /// lengan memegang senjata lewat IK dua-tulang dengan orientasi telapak 3D, twist lengan bawah, jari menggenggam, dan kaki berayun saat berjalan.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public class FpsBody : MonoBehaviour
    {
        public Transform body;                  // instance model Insurgent (anak dari root player)
        public Transform viewArms;
        public SkinnedMeshRenderer viewLegs;
        public Transform cameraTransform;
        public WeaponManager manager;
        public FpsController controller;
        public Transform cameraRoot;

        [Header("Penempatan badan (relatif root player)")]
        public Vector3 bodyOffset = new Vector3(0f, 0f, -0.12f);
        public float eyeHeight = 1.62f;

        [Header("Tangan")]
        public float armScale = 1.0f;           // skala lengan alami (1.0 = tanpa pembengkakan)
        public Vector3 handAimLocal = new Vector3(0f, -0.3f, 1f);
        public float rollRight = 0f;
        public float rollLeft = 0f;
        public float curlRight = 60f;
        public float curlLeft = 70f;
        public Vector3 poleOut = new Vector3(0.55f, -0.82f, -0.15f);

        [Header("Kaki")]
        public float stride = 26f;

        readonly InsurgentRig rig = new InsurgentRig();
        readonly InsurgentRig viewRig = new InsurgentRig();
        AfterOperator after;
        AfterRig portrait;
        FpsWeapon portraitPistol;
        Vector3 savedGunPosition;
        Quaternion savedGunRotation;
        Transform[] sourceBones, viewBones;

        // The camera weapon uses a different origin. In front view render the
        // entire authored pose (including the gun) without a second IK pass.
        internal void BeginPortrait()
        {
            var weapon = manager ? manager.Current : null;
            if (!weapon || (manager.GrenadeActive && !manager.grenade.GripRight)) return;
            if (manager.GrenadeActive)
                portrait = AfterRig.Bind("Player", transform, body, null, manager.grenade.GripRight.parent);
            else if (weapon.kind == WeaponKind.Rifle)
                portrait = AfterRig.Bind("Player", transform, body, weapon.transform);
            else
            {
                portrait = AfterRig.Bind("Player", transform, body);
                portraitPistol = weapon;
                weapon.transform.GetLocalPositionAndRotation(out savedGunPosition, out savedGunRotation);
            }
            if (portrait != null) PosePortrait();
        }

        void PosePortrait()
        {
            portrait.Sample(manager.GrenadeActive ? 586 : 1);
            if (!portraitPistol) return;
            var w = portraitPistol;
            w.transform.SetPositionAndRotation(transform.TransformPoint(w.hipPosition + Vector3.up * (eyeHeight - .17f)),
                transform.rotation * Quaternion.Euler(w.hipEuler));
            rig.ViewTilt = 0;
            rig.PrepareGripCorrection();
            PoseHands(rig, w, HandGripPose.PistolRight, w.gripRight, w.gripLeft);
        }

        internal void EndPortrait()
        {
            if (portraitPistol)
                portraitPistol.transform.SetLocalPositionAndRotation(savedGunPosition, savedGunRotation);
            portraitPistol = null;
            portrait?.Restore();
            portrait = null;
        }

        void InitTorso()
        {
            if (!viewLegs || !Application.isPlaying) return;
            sourceBones = viewLegs.bones;
            viewBones = new Transform[sourceBones.Length];
            for (int i = 0; i < viewBones.Length; i++)
            {
                var proxy = new GameObject(sourceBones[i].name + " FPS").transform;
                proxy.SetParent(viewLegs.transform, false);
                viewBones[i] = proxy;
            }
            viewLegs.bones = viewBones;
        }

        // Fit the camera-only shirt behind the eye. Keep the feet on their
        // world anchors even while the eye lowers for a crouch or landing.
        void FitTorso()
        {
            if (viewBones == null || !viewLegs.enabled) return;
            float eye = transform.InverseTransformPoint(cameraTransform.position).y;
            for (int i = 0; i < viewBones.Length; i++)
            {
                Transform src = sourceBones[i];
                var p = transform.InverseTransformPoint(src.position);
                float u = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(eye * .25f, eye * .88f, p.y));
                p.z = Mathf.Lerp(p.z, Mathf.Min(p.z, -.37f), u);
                viewBones[i].SetPositionAndRotation(transform.TransformPoint(p), src.rotation);
            }
        }
        float phase, ampS, airS;
        // dipakai builder untuk pratinjau di Edit Mode (-1 = otomatis dari controller/weapon)
        [System.NonSerialized] public float previewAmp = -1f, previewPhase = -1f, previewAir = -1f, previewAds = -1f;

        void Init()
        {
            if (rig.Ready || body == null) return;
            rig.Init(transform, body, 1.0f);
            viewRig.Init(cameraTransform, viewArms);
            InitTorso();
            var take = AfterRig.Bind("Player", transform, body);
            if (take != null) after = new AfterOperator(take, transform, false);
        }

        void Awake()
        {
            Init();
            if (after == null) rig.EnableLocomotion();
        }

        void Update()
        {
            if (controller == null || after != null) return;
            rig.DriveLocomotion(controller.ActualHorizontalVelocity,
                controller.enabled && controller.IsGrounded && !controller.IsCrouching, Time.deltaTime);
        }

        /// <summary>Hitung ulang pose badan. Dipanggil tiap LateUpdate (dan oleh tool pratinjau 360°).</summary>
        public void Pose(float dt)
        {
            Init();
            if (!rig.Ready) return;
            if (portrait != null) { PosePortrait(); return; }

            FpsWeapon w = manager != null ? manager.Current : null;
            FpsGrenade g = manager != null ? manager.grenade : null;
            bool hasGrenade = g != null && g.IsActive;
            bool useAfter = after != null && previewAmp < 0;
            bool isPistol = hasGrenade || (w != null && w.kind == WeaponKind.Pistol);
            float adsT = hasGrenade ? 0f : (previewAds >= 0f ? Mathf.Clamp01(previewAds) : (w != null ? w.AdsWeight : 0f));

            // Hitung gerak kaki dulu supaya tinggi lutut (combat stance drop) ikut selaras dengan badan
            Vector3 velocity = controller != null && Application.isPlaying ? controller.ActualHorizontalVelocity : Vector3.zero;
            float speed = velocity.magnitude;
            bool grounded = controller == null || controller.IsGrounded;
            bool sprint = controller != null && controller.IsSprinting;
            float ampT = Mathf.Clamp01(speed / 4.2f);
            float airT = grounded ? 0f : 1f;
            if (previewAmp >= 0f) { ampT = previewAmp; airT = previewAir >= 0f ? previewAir : 0f; }
            if (Application.isPlaying) { ampS = Mathf.MoveTowards(ampS, ampT, dt * 7f); airS = Mathf.MoveTowards(airS, airT, dt * 4f); }
            else { ampS = ampT; airS = airT; }
            float amp = ampS * (1f - airS * 0.6f);
            if (previewPhase >= 0f) phase = previewPhase; else phase += speed * dt * 1.55f;
            if (phase > 628f) phase -= 628f;

            float idleWeight = Mathf.Clamp01(1f - amp * 1.4f) * (1f - airS);
            float eyeDelta = cameraRoot != null ? cameraRoot.localPosition.y - eyeHeight : 0f;

            // True-FPS ADS shoulder weld + aggressive forward combat lean (foto 1-8):
            // 1) Pasang posisi awal & rotasi torso condong maju (~13-16°) dulu
            Vector3 adsShift = isPistol ? Vector3.zero : new Vector3(-0.095f, -0.005f, 0f) * adsT;
            float stanceDropY = -0.052f * idleWeight;
            body.localPosition = bodyOffset + new Vector3(0f, eyeDelta + stanceDropY, 0f) + adsShift;
            body.localRotation = Quaternion.identity;

            rig.ResetUpperBody();

            Transform camT = cameraTransform != null ? cameraTransform : transform;
            Transform gR = w != null ? w.gripRight : null;
            Transform gL = w != null ? w.gripLeft : null;

            float camPitch = camT != null ? Mathf.Asin(Mathf.Clamp(-camT.forward.y, -1f, 1f)) * Mathf.Rad2Deg : 0f;
            rig.ViewTilt = Mathf.Clamp(camPitch / 85f, -1f, 1f);
            float down = Mathf.Max(0f, rig.ViewTilt);
            float bladeYaw = isPistol ? Mathf.Lerp(25f, 26f, adsT) - 19f * down : Mathf.Lerp(22f, 24f, adsT);
            // Share the two-handed sweep between the chest and both shoulder
            // sockets. Measure only animation yaw, never the player's look turn.
            float shoulderTurn = 0f;
            if (!isPistol && gL && gR)
            {
                Vector3 held = camT.InverseTransformDirection(w.transform.forward);
                float yaw = Mathf.Atan2(held.x, held.z) * Mathf.Rad2Deg;
                float neutral = Mathf.LerpAngle(w.hipEuler.y, w.adsEuler.y, adsT);
                shoulderTurn = Mathf.Clamp(Mathf.DeltaAngle(neutral, yaw) * .55f, -25f, 25f);
            }
            float forwardLean = isPistol ? Mathf.Lerp(14f, 17f, adsT) : Mathf.Lerp(15f, 18f, adsT);
            float cheekRoll = isPistol ? 0f : 12f * adsT;
            float headPitch = (isPistol ? 2f : 4f) * adsT + Mathf.Min(0f, camPitch) * 0.78f;
            float chestYaw = bladeYaw + (hasGrenade ? g.ChestTwist : shoulderTurn * (1f - Mathf.Abs(rig.ViewTilt)));
            rig.ApplyTorsoStance(chestYaw, camPitch * 0.18f + forwardLean, cheekRoll, headPitch);

            // 2) Jangkar kepala tetap aman di belakang kamera FPS (pinggul & kaki mundur membentuk garis diagonal foto 5 & 8, nol clipping dahi)
            Vector3 headDelta = rig.HeadLeanDeltaInBody();
            // Make room between the wrists and chest when looking straight down. This
            // moves only the visual body, never the camera or the character controller.
            float back = camPitch > 0f ? 0.16f * down : 0.04f * rig.ViewTilt;
            if (isPistol) back += 0.12f * down * down;
            body.localPosition += new Vector3(0f, -headDelta.y * 0.5f - stanceDropY * down, -headDelta.z - back);

            if (hasGrenade)
            {
                if (!useAfter) PoseGrenadeHands(rig, g);
                if (viewRig.Ready)
                {
                    if (!viewArms.gameObject.activeSelf) viewArms.gameObject.SetActive(true);
                    Vector3 socket = new Vector3(0f, -0.135f, -0.17f) + g.ShoulderOffset;
                    viewArms.SetLocalPositionAndRotation(socket, Quaternion.Euler(0f, 16f + g.ChestTwist * 0.45f, 0f));
                    viewRig.ResetUpperBody();
                    PoseGrenadeHands(viewRig, g);
                }
            }
            else
            {
                HandGripPose poseR = isPistol ? HandGripPose.PistolRight : HandGripPose.RifleRight;
                if (!useAfter) PoseHands(rig, w, poseR, gR, gL);
                if (viewRig.Ready)
                {
                    bool visible = w != null && w.gameObject.activeInHierarchy;
                    if (viewArms.gameObject.activeSelf != visible) viewArms.gameObject.SetActive(visible);
                    if (visible)
                    {
                        // Camera-space shoulder sockets are independent of the gait animator.
                        Vector3 socket = isPistol ? new Vector3(0f,-0.135f,-0.17f)
                            : new Vector3(-0.078f * adsT,-0.136f,-0.18f);
                        viewArms.SetLocalPositionAndRotation(socket + w.ShoulderOffset,
                            Quaternion.Euler(0f, isPistol ? 19f : bladeYaw + shoulderTurn, 0f));
                        viewRig.ResetUpperBody();
                        PoseHands(viewRig, w, poseR, gR, gL);
                    }
                }
            }

            if (useAfter)
            {
                after.Tick(dt, velocity, adsT, w ? w.SecondsSinceShot : 999, w ? w.ReloadProgress : 0,
                    controller && controller.IsCrouching, sprint, grounded, hasGrenade ? g.AfterFrame : 0);
                // Camera weapons can diverge from the reference AK pose (pitch, recoil, switching).
                // Keep the separate view arms on the actual weapon, and re-grip the world model.
                if (hasGrenade || w)
                {
                    rig.PrepareGripCorrection();
                    if (hasGrenade) PoseGrenadeHands(rig, g);
                    else PoseHands(rig, w, isPistol ? HandGripPose.PistolRight : HandGripPose.RifleRight, gR, gL);
                }
            }
            else rig.PoseLegs(phase, amp, airS, sprint, velocity, dt > 0f && previewAmp < 0f);
            FitTorso();
        }

        void PoseHands(InsurgentRig skeleton, FpsWeapon weapon, HandGripPose right, Transform gripR, Transform gripL)
        {
            skeleton.SolveRightArm(gripR, right, gripR ? default : transform.TransformPoint(0.2f, 1f, 0.3f));
            if (weapon != null && weapon.ReloadPose != null)
                weapon.ReloadPose.PoseLeft(skeleton, gripL, default);
            else
                skeleton.PoseSupportHand(gripL, weapon != null && weapon.kind == WeaponKind.Pistol
                    ? HandGripPose.PistolLeft : HandGripPose.RifleLeft, transform.TransformPoint(-0.22f, 0.95f, 0.14f));
        }

        void PoseGrenadeHands(InsurgentRig skeleton, FpsGrenade grenade)
        {
            var rightPose = grenade.UseOverhandPose ? HandGripPose.GrenadeRightOverhand : HandGripPose.GrenadeRight;
            var leftPose = grenade.UsePinPinchPose ? HandGripPose.GrenadeLeft : HandGripPose.GrenadeLeftAim;
            skeleton.PoseRightHand(grenade.GripRight, rightPose,
                transform.TransformPoint(0.2f, 1.15f, 0.3f), grenade.RightRelease);
            skeleton.PoseSupportHand(grenade.GripLeft, leftPose,
                transform.TransformPoint(-0.26f, 0.98f, 0.18f), default, 0f, grenade.LeftRelease, 0f);
        }

        /// <summary>Kembalikan seluruh tulang ke rest pose sebelum di-clone oleh AllyBody saat runtime.</summary>
        public void ResetToRestPose()
        {
            after?.Restore();
            if (rig.Ready) rig.ResetAllToRest();
        }

        public string DebugReach()
        {
            Init();
            FpsWeapon w = manager != null ? manager.Current : null;
            return rig.ReachReport(w != null ? w.gripLeft : null, w != null ? w.gripRight : null)
                + "cam " + (cameraTransform != null ? cameraTransform.position.ToString("F2") : "-");
        }

        void LateUpdate() { Pose(Time.deltaTime); }
    }
}
