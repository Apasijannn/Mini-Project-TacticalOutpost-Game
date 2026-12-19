using Outpost.Player;
using UnityEngine;

namespace Outpost.Enemy
{
    /// <summary>
    /// Rock thrown by a ranged zombie. Held in the hand until release, then flies a ballistic arc (manual integration
    /// plus a sphere cast per frame, so it never tunnels through thin walls). Hits the player or an ally, or breaks on
    /// the street into a few chunks that settle and sink away.
    /// </summary>
    public sealed class RockProjectile : MonoBehaviour
    {
        const float Life = 6f;
        float radius;
        Vector3 heldScale;
        static int mask = -1;
        static AudioClip crack;

        Vector3 velocity, spin;
        float damage, age;
        bool flying;

        /// <summary>Spawns a rock in the hand. It follows the hand until Launch or Drop.</summary>
        public static RockProjectile Hold(GameObject prefab, Transform hand, float scale)
        {
            var go = Instantiate(prefab, hand.position, Random.rotation);
            go.name = "Thrown rock";
            foreach (var c in go.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
            var look = go.GetComponentInChildren<Renderer>();
            float size = look != null ? Mathf.Max(look.bounds.size.x, look.bounds.size.y, look.bounds.size.z) : 1f;
            go.transform.localScale *= scale / Mathf.Max(.01f, size);                 // 'scale' = rock diameter in metres
            go.transform.SetParent(hand, true);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var rock = go.AddComponent<RockProjectile>();
            rock.radius = scale * .5f;
            rock.heldScale = go.transform.localScale;
            return rock;
        }

        internal void Follow(Vector3 point, float weight)
        {
            transform.position = point;
            transform.localScale = heldScale * Mathf.Max(.001f, weight);
        }

        public void Launch(Vector3 v, float hitDamage)
        {
            transform.localScale = heldScale;
            transform.SetParent(null, true);
            velocity = v; damage = hitDamage; flying = true;
            spin = Random.onUnitSphere * Random.Range(360f, 720f);
            if (mask < 0) mask = ~((1 << 9) | (1 << 14) | (1 << 2) | (1 << 5) | (1 << 1));   // not Enemy, Marker, Ignore Raycast, UI, TransparentFX
        }

        /// <summary>Thrower interrupted: the rock just falls out of the hand, harmless.</summary>
        public void Drop() { Launch(Vector3.down * .5f, 0f); }

        void Update()
        {
            if (!flying) return;
            float dt = Time.deltaTime;
            age += dt;
            velocity += Physics.gravity * dt;
            Vector3 step = velocity * dt;
            if (Physics.SphereCast(transform.position, radius, step.normalized, out var hit, step.magnitude, mask, QueryTriggerInteraction.Ignore))
            {
                Impact(hit.point, hit.normal, hit.collider);
                return;
            }
            transform.position += step;
            transform.Rotate(spin * dt, Space.World);
            if (age > Life) Destroy(gameObject);
        }

        void Impact(Vector3 point, Vector3 normal, Collider other)
        {
            flying = false;
            if (damage > 0f)
            {
                var player = other.GetComponentInParent<PlayerHealth>();
                if (player != null && !player.IsDead) player.TakeDamage(damage, point, velocity.normalized);
                else
                {
                    var ally = other.GetComponentInParent<IAllyTarget>();
                    if (ally != null && ally.IsTargetable) ally.TakeHit(damage, new Vector3(velocity.x, 0, velocity.z).normalized);
                }
            }
            AudioSource.PlayClipAtPoint(Crack(), point, (damage > 0f ? .9f : .35f) * Outpost.UI.GameOptions.ActiveSfxVolume);
            Shatter(point, normal);
            Destroy(gameObject);
        }

        /// <summary>Three smaller copies of the rock bounce off the impact point and sink into the ground.</summary>
        void Shatter(Vector3 point, Vector3 normal)
        {
            var mesh = GetComponentInChildren<MeshFilter>(); var look = GetComponentInChildren<MeshRenderer>();
            if (mesh == null || look == null) return;
            Vector3 bounce = Vector3.Reflect(velocity, normal) * .25f;
            for (int i = 0; i < 3; i++)
            {
                var chunk = new GameObject("Rock chunk", typeof(MeshFilter), typeof(MeshRenderer), typeof(SphereCollider), typeof(Rigidbody));
                chunk.layer = 2;                                                       // Ignore Raycast: bullets and AI ignore it
                chunk.transform.SetPositionAndRotation(point + normal * .12f + Random.insideUnitSphere * .08f, Random.rotation);
                chunk.transform.localScale = mesh.transform.lossyScale * Random.Range(.35f, .5f);
                chunk.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var r = chunk.GetComponent<MeshRenderer>(); r.sharedMaterials = look.sharedMaterials; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                chunk.GetComponent<SphereCollider>().radius = mesh.sharedMesh.bounds.extents.magnitude * .45f;
                var body = chunk.GetComponent<Rigidbody>();
                body.mass = .3f; body.excludeLayers = (1 << 8) | (1 << 9);
                body.linearVelocity = bounce + (Random.onUnitSphere + normal) * 2.2f;
                body.angularVelocity = Random.onUnitSphere * 9f;
                chunk.AddComponent<SinkAway>();
            }
        }

        /// <summary>Short stone crack: noise burst with a low thump, made once.</summary>
        static AudioClip Crack()
        {
            if (crack != null) return crack;
            const int rate = 22050, length = rate / 3; var data = new float[length]; var rng = new System.Random(5); float low = 0, peak = 0;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate, white = (float)rng.NextDouble() * 2 - 1;
                low += (white - low) * .18f;
                data[i] = (white * .55f * Mathf.Exp(-t * 60f) + low * 1.4f * Mathf.Exp(-t * 14f) + Mathf.Sin(t * 2 * Mathf.PI * 70) * Mathf.Exp(-t * 22f) * .6f);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (int i = 0; i < length; i++) data[i] *= .95f / peak;
            crack = AudioClip.Create("Rock crack", length, 1, rate, false); crack.SetData(data, 0);
            return crack;
        }

        sealed class SinkAway : MonoBehaviour
        {
            float born;
            void Start() { born = Time.time; }
            void Update()
            {
                float t = Time.time - born;
                if (t < 2.2f) return;
                if (TryGetComponent<Rigidbody>(out var body)) { Destroy(body); Destroy(GetComponent<Collider>()); }
                transform.position += Vector3.down * .25f * Time.deltaTime;
                if (t > 3.6f) Destroy(gameObject);
            }
        }
    }
}
