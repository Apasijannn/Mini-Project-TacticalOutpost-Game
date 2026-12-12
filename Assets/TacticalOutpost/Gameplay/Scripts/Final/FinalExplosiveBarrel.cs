using System.Collections;
using Outpost.Player;
using UnityEngine;

namespace Outpost.Final
{
    [DisallowMultipleComponent]
    internal sealed class FinalExplosiveBarrel : MonoBehaviour, IDamageable
    {
        internal const int RequiredHits = 3;

        FinalSession session;
        Collider body;
        FinalBarrelBlast blast;
        FinalBarrelVisuals visuals;
        float fuseDelay;
        int hitsRemaining = RequiredHits;

        internal void Bind(FinalSession owner, Collider shell, float seconds, FinalBarrelBlast blast, FinalBarrelVisuals visuals)
        {
            session = owner;
            body = shell;
            fuseDelay = seconds;
            this.blast = blast;
            this.visuals = visuals;
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection)
        {
            if (amount <= 0f || hitsRemaining == 0 || !session.Running) return;
            visuals.Impact(--hitsRemaining, hitPoint, -hitDirection);
            if (hitsRemaining == 0) StartCoroutine(Detonate());
        }

        IEnumerator Detonate()
        {
            visuals.Prime();
            yield return new WaitForSeconds(fuseDelay);
            if (!session.Running)
            {
                visuals.Cancel();
                yield break;
            }

            Vector3 center = body.bounds.center;
            body.enabled = false;
            visuals.Detonate(center);
            blast.Apply(center);
            Destroy(gameObject, visuals.BlastLifetime);
            yield return visuals.FadeFlash();
        }
    }
}
