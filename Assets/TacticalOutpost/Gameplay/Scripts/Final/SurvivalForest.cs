using System;
using UnityEngine;

namespace Outpost.Final
{
    // Serialized by Tools/Integration/TrainSurvival.py. No Python dependency in the build.
    internal sealed class SurvivalForest
    {
        [Serializable] sealed class Data { public Tree[] trees = null; }
        [Serializable] sealed class Tree { public Node[] nodes = null; }
        [Serializable] sealed class Node
        {
            public int feature = -1, left = -1, right = -1;
            public float threshold = 0;
            public float[] p = null;
        }
        readonly Data model;
        public bool Enabled = true;
        public bool Available => model?.trees != null && model.trees.Length != 0;
        public SurvivalForest()
        {
            var file = Resources.Load<TextAsset>("SurvivalForest");
            if (file != null) model = JsonUtility.FromJson<Data>(file.text);
        }

        internal Vector3 Predict(DdaModel.Components c)
        {
            if (!Available) return Vector3.up;
            var features = new Vector4(c.accuracy, c.damage, c.generator, c.killRate);
            var result = Vector3.zero;
            foreach (var tree in model.trees)
            {
                var n = tree.nodes[0];
                while (n.feature >= 0)
                    n = tree.nodes[features[n.feature] <= n.threshold ? n.left : n.right];
                result += new Vector3(n.p[0], n.p[1], n.p[2]);
            }
            return result / model.trees.Length;
        }

        public bool CanBlend(PerformanceWindow w) => Available && Enabled && w.seconds >= 10 && (w.shots > 0 || w.damageTaken + w.generatorLoss > 0);
        public float Blend(DdaModel.Components c, PerformanceWindow w)
        {
            if (!CanBlend(w)) return c.score;
            Vector3 p = Predict(c);
            return Mathf.Lerp(c.score, p.y * .5f + p.z, .2f);
        }
    }
}
