using Outpost.Enemy;
using UnityEngine;

namespace Outpost.Final
{
    internal sealed class RuntimeEnemyConfig : MonoBehaviour
    {
        internal EnemyConfig owned;
        void OnDestroy() { if (owned != null) Destroy(owned); }
    }
}
