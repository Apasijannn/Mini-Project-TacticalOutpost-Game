"""Rebuild the small optional survival skill model. All samples are simulated."""
from pathlib import Path
import json
import numpy as np
from sklearn.ensemble import RandomForestClassifier
from sklearn.metrics import confusion_matrix, f1_score

rng = np.random.default_rng(713)
# One independent virtual player per row. High normalized values are good.
skill = rng.uniform(size=6000)
pressure = rng.normal(0, .15, len(skill))
shape = (len(skill), 4)
features = np.clip(skill[:, None] - pressure[:, None] * [.1, .8, .9, .4]
                   + rng.normal(size=shape) * [.25, .21, .24, .22], 0, 1)
labels = np.digitize(skill, [.35, .65])
forest = RandomForestClassifier(n_estimators=11, max_depth=4, min_samples_leaf=35,
                                random_state=713).fit(features[:4800], labels[:4800])
pred = forest.predict(features[4800:])
print("Synthetic held-out macro-F1", f1_score(labels[4800:], pred, average="macro"))
print(confusion_matrix(labels[4800:], pred))

trees = []
for estimator in forest.estimators_:
    t = estimator.tree_
    nodes = []
    for i in range(t.node_count):
        probs = t.value[i, 0]
        nodes.append(dict(feature=int(t.feature[i]), threshold=round(float(t.threshold[i]), 7),
                          left=int(t.children_left[i]), right=int(t.children_right[i]),
                          p=np.round(probs / probs.sum(), 6).tolist()))
    trees.append(dict(nodes=nodes))
out = Path(__file__).resolve().parents[2] / "Assets/TacticalOutpost/Gameplay/Resources/SurvivalForest.json"
out.write_text(json.dumps(dict(trees=trees), separators=(",", ":")) + "\n", encoding="utf-8")
for x in [0.1, 0.5, 0.9]:
    print(x, forest.predict_proba([[x] * 4]))
