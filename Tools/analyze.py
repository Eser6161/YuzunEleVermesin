"""
Toplanan veriyi inceler: (1) hangi blendshape hangi duyguda yükseliyor,
(2) mevcut elle yazılmış formüller ne kadar doğru, (3) veriden öğrenilen model ne kadar doğru.
Kullanım: python analyze.py data\\ben_*.csv [--export]
"""
import csv
import glob
import json
import os
import sys

import numpy as np

EMO = ["happiness", "anger", "sadness", "surprise", "disgust", "fear"]
GAIN = dict(happiness=1.5, anger=2.0, sadness=2.0, surprise=1.6, disgust=2.0, fear=1.8)


def load(paths):
    rows = []
    for p in paths:
        with open(p, encoding="utf-8") as f:
            r = list(csv.reader(f))
        head, body = r[0], r[1:]
        names = head[4:]
        for line in body:
            rows.append((line[0], int(line[1]), line[2], [float(x) for x in line[4:]]))
    return names, rows


def calibrate(names, rows):
    """Oyundaki Calibration ile aynı: nötr ortalama çıkar, (v-b)/max(0.2,1-b)."""
    out = []
    for subj in sorted({r[0] for r in rows}):
        sr = [r for r in rows if r[0] == subj]
        neutral = np.array([r[3] for r in sr if r[2] == "neutral"])
        b = neutral.mean(axis=0)
        rng = np.maximum(0.2, 1 - b)
        for r in sr:
            x = np.clip((np.array(r[3]) - b) / rng, 0, 1)
            out.append((r[0], r[1], r[2], x))
    return out


def rule_scores(names, x):
    g = lambda n: x[names.index(n)]
    avg = lambda a: (g(a + "Left") + g(a + "Right")) / 2
    s = dict(
        happiness=0.75 * avg("mouthSmile") + 0.25 * avg("cheekSquint"),
        anger=0.50 * avg("browDown") + 0.20 * avg("mouthPress") + 0.15 * avg("noseSneer") + 0.15 * avg("eyeSquint"),
        sadness=0.55 * avg("mouthFrown") + 0.45 * g("browInnerUp"),
        surprise=0.20 * g("browInnerUp") + 0.25 * avg("browOuterUp") + 0.30 * avg("eyeWide") + 0.25 * g("jawOpen"),
        disgust=0.50 * avg("noseSneer") + 0.30 * avg("mouthUpperUp") + 0.20 * avg("browDown"),
        fear=0.35 * avg("eyeWide") + 0.30 * g("browInnerUp") + 0.25 * avg("mouthStretch") + 0.10 * g("jawOpen"),
    )
    return {k: min(1.0, v * GAIN[k]) for k, v in s.items()}


def sigmoid(z):
    return 1.0 / (1.0 + np.exp(-np.clip(z, -30, 30)))


def fit_ovr(X, t, l2=0.001, lr=1.0, steps=3000):
    """Tek bir duygu için lojistik regresyon (pozitif sınıf dengeli ağırlıklandırılır)."""
    n, d = X.shape
    w, b = np.zeros(d), 0.0
    pos_w = (n - t.sum()) / max(1.0, t.sum())
    sw = np.where(t == 1, pos_w, 1.0)
    sw = sw / sw.mean()
    for _ in range(steps):
        g = (sigmoid(X @ w + b) - t) * sw / n
        w -= lr * (X.T @ g + l2 * w)
        b -= lr * g.sum()
    return w, b


def softmax(z):
    z = z - z.max(axis=1, keepdims=True)
    e = np.exp(z)
    return e / e.sum(axis=1, keepdims=True)


def fit(X, y, k, l2=0.05, lr=0.5, steps=1500):
    n, d = X.shape
    W = np.zeros((d, k))
    b = np.zeros(k)
    Y = np.eye(k)[y]
    for _ in range(steps):
        P = softmax(X @ W + b)
        G = (P - Y) / n
        W -= lr * (X.T @ G + l2 * W)
        b -= lr * G.sum(axis=0)
    return W, b


def confusion(true, pred, labels):
    m = np.zeros((len(labels), len(labels)), dtype=int)
    for t, p in zip(true, pred):
        m[labels.index(t), labels.index(p)] += 1
    return m


def print_conf(m, labels):
    print("          " + " ".join("%9s" % l[:9] for l in labels))
    for i, l in enumerate(labels):
        tot = max(1, m[i].sum())
        print("%-9s " % l[:9] + " ".join("%8.0f%%" % (100 * v / tot) for v in m[i]) + "   <- gerçek")


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    export = "--export" in sys.argv
    paths = sorted(p for a in args for p in glob.glob(a)) or sorted(glob.glob(os.path.join("data", "*.csv")))
    names, raw = load(paths)
    data = calibrate(names, raw)
    labels = ["neutral"] + EMO
    print("Dosya: %d, örnek: %d, kişi: %s\n" % (len(paths), len(data), sorted({d[0] for d in data})))

    print("=== 1) Her duyguda en çok yükselen blendshape'ler (kalibre edilmiş ortalama) ===")
    for e in EMO:
        m = np.mean([d[3] for d in data if d[2] == e], axis=0)
        top = np.argsort(-m)[:6]
        print("%-10s " % e + ", ".join("%s %.2f" % (names[i], m[i]) for i in top))

    print("\n=== 2) Mevcut elle yazılmış formüller (en yüksek skor = tahmin, 0.25 altı = nötr) ===")
    true, pred = [], []
    for subj, rnd, lab, x in data:
        s = rule_scores(names, x)
        best = max(s, key=s.get)
        pred.append(best if s[best] >= 0.25 else "neutral")
        true.append(lab)
    m = confusion(true, pred, labels)
    print_conf(m, labels)
    print("Doğruluk: %.1f%%" % (100 * np.trace(m) / m.sum()))

    print("\n=== 3) Veriden öğrenilen model: her duygu için ayrı dedektör (tur bazlı çapraz doğrulama) ===")
    print("Oyundaki gibi mutlak eşikle ölçülür: skor >= eşik ise 'bu duygu var' denir.")
    X = np.array([d[3] for d in data])
    y = np.array([labels.index(d[2]) for d in data])
    rounds = np.array([d[1] for d in data])
    P = np.zeros((len(y), len(EMO)))
    for r in sorted(set(rounds)):
        tr, te = rounds != r, rounds == r
        for k in range(1, len(labels)):
            w, b = fit_ovr(X[tr], (y[tr] == k).astype(float))
            P[te, k - 1] = sigmoid(X[te] @ w + b)
    for thr in (0.5, 0.7, 0.85):
        pred = P >= thr
        rec = ["%s %3.0f%%" % (EMO[k - 1][:5], 100 * pred[y == k, k - 1].mean()) for k in range(1, len(labels))]
        fp = ["%s %2.0f%%" % (EMO[k - 1][:5], 100 * pred[(y != k) & (y != 0), k - 1].mean()) for k in range(1, len(labels))]
        fpn = ["%s %2.0f%%" % (EMO[k - 1][:5], 100 * pred[y == 0, k - 1].mean()) for k in range(1, len(labels))]
        print("eşik %.2f | yakalama     : %s" % (thr, "  ".join(rec)))
        print("          | yanlış (başka duygu): %s" % "  ".join(fp))
        print("          | yanlış (nötr yüz)   : %s" % "  ".join(fpn))

    if export:
        Ws, bs = [], []
        for k in range(1, len(labels)):
            w, b = fit_ovr(X, (y == k).astype(float))
            Ws.append(w.round(5).tolist())
            bs.append(round(float(b), 5))
        i = int(np.where(y == labels.index("sadness"))[0][100])
        check_scores = [float(sigmoid(X[i] @ np.array(Ws[k]) + bs[k])) for k in range(len(EMO))]
        out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "emotion_model.json")
        with open(out, "w", encoding="utf-8") as f:
            json.dump({
                "emotions": EMO, "blendshapes": names, "W": Ws, "b": bs,
                "check": {"x": [round(float(v), 5) for v in X[i]], "scores": [round(s, 5) for s in check_scores]},
            }, f)
        print("\nModel yazıldı:", out)


if __name__ == "__main__":
    main()
