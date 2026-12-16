using Outpost.Enemy;
using Outpost.Player;
using UnityEngine;

namespace Outpost.Final
{
    internal sealed class FinalBarrelBlast
    {
        readonly float radius;
        readonly float radiusSquared;
        readonly float enemyDamage;
        readonly float playerDamage;
        readonly int occluders;

        internal FinalBarrelBlast(FinalProfile.BarrelSettings settings)
        {
            radius = settings.radius;
            radiusSquared = radius * radius;
            enemyDamage = settings.enemyDamage;
            playerDamage = settings.playerDamage;
            occluders = ~LayerMask.GetMask("Player", "Enemy", "Marker", "Ignore Raycast", "UI");
        }

        internal void Apply(Vector3 center)
        {
            // Killing a contact removes it from Alive, so traverse in reverse.
            for (int i = EnemyHealth.Alive.Count - 1; i >= 0; i--)
            {
                var enemy = EnemyHealth.Alive[i];
                Vector3 offset = enemy.transform.position + Vector3.up * 0.9f - center;
                float strength = StrengthAt(center, offset);
                if (strength <= 0f) continue;
                float damage = enemyDamage * strength;
                Vector3 launch = damage >= enemy.Health ? LaunchVelocity(offset, strength) : Vector3.zero;
                enemy.TakeBlastDamage(damage, offset, launch);
            }

            var player = PlayerHealth.Instance;
            if (player == null || player.IsDead) return;
            // The rumble travels farther than the gameplay damage radius.
            player.GetComponent<FpsController>().ShakeCamera(center, 26f);
            HudEvents.NotifyBlast(center, radius);
            Vector3 chest = player.transform.position + Vector3.up;
            Vector3 delta = chest - center;
            float strengthAtPlayer = StrengthAt(center, delta);
            if (strengthAtPlayer > 0f) player.TakeDamage(playerDamage * strengthAtPlayer, chest, delta.normalized);
        }

        float StrengthAt(Vector3 center, Vector3 offset)
        {
            float squared = offset.sqrMagnitude;
            if (squared >= radiusSquared) return 0f;
            float distance = Mathf.Sqrt(squared);
            if (distance > 0.001f && Physics.Raycast(center, offset / distance, distance, occluders, QueryTriggerInteraction.Ignore)) return 0f;
            return 1f - distance / radius;
        }

        static Vector3 LaunchVelocity(Vector3 offset, float strength)
        {
            offset.y = 0f;
            return offset.normalized * Mathf.Lerp(4f, 9f, strength) + Vector3.up * Mathf.Lerp(2f, 4.5f, strength);
        }
    }
}
