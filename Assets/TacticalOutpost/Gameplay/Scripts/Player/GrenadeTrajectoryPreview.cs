using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Outpost.Player
{
    /// <summary>
    /// Minimal tactical throw preview: thin parabolic line + small circular impact dot
    /// stopping at the exact first collider hit (wall, elevated prop, or ground).
    /// Uses a true circular disc mesh (never a quad) so zero square edges appear in fog or lighting.
    /// No blast radius indicator.
    /// </summary>
    internal sealed class GrenadeTrajectoryPreview : System.IDisposable
    {
        readonly GameObject root;
        readonly LineRenderer line;
        readonly GameObject marker;
        readonly Mesh discMesh;
        readonly Material lineMat;
        readonly Material dotMat;
        readonly List<Vector3> points = new List<Vector3>(GrenadePhysics.MaxSimulationSteps + 2);
        Vector3[] arrayBuffer = new Vector3[GrenadePhysics.MaxSimulationSteps + 2];

        internal bool Visible => root != null && root.activeSelf;
        internal bool HasImpact { get; private set; }
        internal Vector3 LastImpactPoint { get; private set; }
        internal Vector3 LastImpactNormal { get; private set; }

        internal GrenadeTrajectoryPreview(Transform parent)
        {
            root = new GameObject("Grenade Trajectory Preview");
            root.transform.SetParent(parent, false);

            var lineShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            lineMat = new Material(Shader.Find("Sprites/Default")) { name = "Grenade Trajectory Line" };

            line = root.AddComponent<LineRenderer>();
            line.sharedMaterial = lineMat;
            line.useWorldSpace = true;
            line.loop = false;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 4;
            line.numCornerVertices = 2;
            line.alignment = LineAlignment.View;

            // Sleek thin line: narrow near camera so it never looks like a wide ribbon.
            line.widthCurve = new AnimationCurve(
                new Keyframe(0f, 0.007f),
                new Keyframe(0.35f, 0.014f),
                new Keyframe(0.85f, 0.017f),
                new Keyframe(1f, 0.012f));

            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.94f, 0.84f), 0f),
                    new GradientColorKey(new Color(1f, 0.60f, 0.18f), 0.7f),
                    new GradientColorKey(new Color(1f, 0.49f, 0.12f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0.08f, 0f),
                    new GradientAlphaKey(0.75f, 0.16f),
                    new GradientAlphaKey(0.90f, 0.90f),
                    new GradientAlphaKey(0.95f, 1f),
                });
            line.colorGradient = grad;

            // True circular geometry (inner dot + clean thin ring) so there is zero quad edge artifact.
            discMesh = CreateCircularDotMesh(28);
            dotMat = new Material(lineShader) { name = "Grenade Impact Dot" };
            if (dotMat.HasProperty("_BaseColor")) dotMat.SetColor("_BaseColor", new Color(1f, 0.56f, 0.16f, 0.95f));
            if (dotMat.HasProperty("_Color")) dotMat.SetColor("_Color", new Color(1f, 0.56f, 0.16f, 0.95f));

            marker = new GameObject("Impact Dot");
            marker.transform.SetParent(root.transform, false);
            var mf = marker.AddComponent<MeshFilter>();
            mf.sharedMesh = discMesh;
            var mr = marker.AddComponent<MeshRenderer>();
            mr.sharedMaterial = dotMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            root.SetActive(false);
        }

        internal void UpdatePreview(Camera cam, FpsController controller)
        {
            if (cam == null) { Hide(); return; }
            GrenadePhysics.ComputeLaunch(cam, controller, out Vector3 startPos, out Vector3 startVel);
            GrenadePhysics.SimulateUntilFirstImpact(startPos, startVel, points, out bool hit, out Vector3 hitPoint, out Vector3 hitNormal);

            int count = points.Count;
            if (count < 2) { Hide(); return; }
            if (arrayBuffer.Length < count) arrayBuffer = new Vector3[count];
            for (int i = 0; i < count; i++) arrayBuffer[i] = points[i];

            if (!root.activeSelf) root.SetActive(true);
            line.positionCount = count;
            line.SetPositions(arrayBuffer);

            HasImpact = hit;
            LastImpactPoint = hitPoint;
            LastImpactNormal = hitNormal;

            marker.SetActive(hit);
            if (hit)
            {
                marker.transform.position = hitPoint + hitNormal * 0.018f;
                marker.transform.rotation = Quaternion.LookRotation(hitNormal, Mathf.Abs(hitNormal.y) > 0.95f ? Vector3.forward : Vector3.up);
                float camDist = Vector3.Distance(cam.transform.position, hitPoint);
                float radius = Mathf.Clamp(0.065f + camDist * 0.0035f, 0.065f, 0.16f);
                marker.transform.localScale = Vector3.one * radius;
            }
        }

        internal void Hide()
        {
            HasImpact = false;
            if (root != null && root.activeSelf) root.SetActive(false);
        }

        /// <summary>Builds a double-sided circular disc + crisp outer ring in XY plane (unit radius 1.0).</summary>
        static Mesh CreateCircularDotMesh(int segments)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();

            // Inner filled circle (radius 0.48)
            int centerIdx = verts.Count;
            verts.Add(Vector3.zero);
            for (int i = 0; i < segments; i++)
            {
                float a = (2f * Mathf.PI * i) / segments;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.48f, Mathf.Sin(a) * 0.48f, 0f));
            }
            for (int i = 0; i < segments; i++)
            {
                int a = centerIdx + 1 + i;
                int b = centerIdx + 1 + ((i + 1) % segments);
                tris.Add(centerIdx); tris.Add(b); tris.Add(a);
                tris.Add(centerIdx); tris.Add(a); tris.Add(b);
            }

            // Clean thin outer ring (radius 0.78..1.00)
            int ringBase = verts.Count;
            for (int i = 0; i < segments; i++)
            {
                float a = (2f * Mathf.PI * i) / segments;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                verts.Add(new Vector3(c * 0.78f, s * 0.78f, 0f));
                verts.Add(new Vector3(c * 1.00f, s * 1.00f, 0f));
            }
            for (int i = 0; i < segments; i++)
            {
                int n = (i + 1) % segments;
                int i0 = ringBase + i * 2;
                int o0 = ringBase + i * 2 + 1;
                int i1 = ringBase + n * 2;
                int o1 = ringBase + n * 2 + 1;
                tris.Add(i0); tris.Add(o1); tris.Add(o0);
                tris.Add(i0); tris.Add(i1); tris.Add(o1);
                tris.Add(i0); tris.Add(o0); tris.Add(o1);
                tris.Add(i0); tris.Add(o1); tris.Add(i1);
            }

            var mesh = new Mesh { name = "Grenade Impact Dot Mesh" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            if (root != null) Object.Destroy(root);
            if (discMesh != null) Object.Destroy(discMesh);
            if (lineMat != null) Object.Destroy(lineMat);
            if (dotMat != null) Object.Destroy(dotMat);
        }
    }
}
