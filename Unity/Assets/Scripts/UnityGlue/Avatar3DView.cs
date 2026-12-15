using System.Collections.Generic;
using UnityEngine;
using TabuYuz.Core;

namespace TabuYuz.UnityGlue
{
    /// <summary>
    /// Kodla kurulan 3B karakter (hazır model/indirme yok). Yüz ifadesi (FaceAvatarState) ve vücut/el iskeleti
    /// (AvatarPose3D) ile hareket eder, ayrı bir kamerayla bir RenderTexture'a çizilir.
    /// Karakter sahnenin çok uzağında (x = 1000) durur, oyunun ana kamerası onu görmez.
    ///
    /// İleride hazır, ARKit uyumlu bir model kullanılırsa sadece bu sınıf değişir: aynı 52 blendshape adı
    /// SkinnedMeshRenderer.SetBlendShapeWeight ile doğrudan aktarılabilir.
    /// </summary>
    public sealed class Avatar3DView
    {
        public RenderTexture Texture { get; private set; }

        private static readonly Color Skin = new Color(0.96f, 0.78f, 0.60f);
        private static readonly Color NoseSkin = new Color(0.92f, 0.70f, 0.54f);
        private static readonly Color Shirt = new Color(0.27f, 0.43f, 0.71f);
        private static readonly Color Lip = new Color(0.70f, 0.28f, 0.28f);
        private static readonly Color BrowColor = new Color(0.25f, 0.15f, 0.10f);
        private static readonly Color EyeWhite = new Color(0.97f, 0.97f, 0.97f);
        private static readonly Color PupilColor = new Color(0.08f, 0.08f, 0.10f);
        private static readonly Color MouthInside = new Color(0.30f, 0.06f, 0.08f);
        private static readonly Color Cheek = new Color(0.95f, 0.55f, 0.55f);

        // MediaPipe el bağlantıları (21 çift).
        private static readonly int[] HandLinks =
        {
            0, 1, 1, 2, 2, 3, 3, 4, 0, 5, 5, 6, 6, 7, 7, 8, 5, 9, 9, 10, 10, 11, 11, 12,
            9, 13, 13, 14, 14, 15, 15, 16, 13, 17, 0, 17, 17, 18, 18, 19, 19, 20
        };
        private const int LinkCount = 21;
        private const int LipPoints = 9;

        private readonly List<Material> _materials = new List<Material>();
        private readonly GameObject _root;
        private readonly GameObject _camGo;
        private readonly Camera _cam;
        private readonly AvatarPose3D _default = AvatarPose3D.Default();

        // Vücut
        private readonly Transform _torso, _neck;
        private readonly Transform[] _shoulderBall = new Transform[2];
        private readonly Transform[] _upper = new Transform[2];
        private readonly Transform[] _elbowBall = new Transform[2];
        private readonly Transform[] _fore = new Transform[2];
        private readonly Transform[] _wristBall = new Transform[2];
        private readonly Transform[][] _handLink = { new Transform[LinkCount], new Transform[LinkCount] };
        private readonly Transform[][] _handJoint = { new Transform[PoseFrame.HandPoints], new Transform[PoseFrame.HandPoints] };

        // Kafa ve yüz
        private readonly Transform _head;
        private readonly Transform[] _eyeWhite = new Transform[2];
        private readonly Transform[] _pupil = new Transform[2];
        private readonly Transform[] _lid = new Transform[2];
        private readonly Transform[] _brow = new Transform[2];
        private readonly Transform[] _cheek = new Transform[2];
        private readonly Transform _nose, _mouthIn;
        private readonly Transform[] _lipTop = new Transform[LipPoints];
        private readonly Transform[] _lipBottom = new Transform[LipPoints];

        public Avatar3DView(int size = 256)
        {
            Texture = new RenderTexture(size, size, 16, RenderTextureFormat.ARGB32);
            Texture.antiAliasing = 4;
            Texture.Create();

            // Play sırasında kod yeniden derlenirse eski karakter sahnede kalır: önce onu temizle.
            RemoveLeftovers("Avatar3D");
            RemoveLeftovers("Avatar3DCamera");

            _root = new GameObject("Avatar3D");
            _root.transform.position = new Vector3(1000f, 0f, 0f);

            // Kamera
            _camGo = new GameObject("Avatar3DCamera");
            _camGo.transform.position = new Vector3(1000f, 0.2f, -5.6f);
            _cam = _camGo.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.14f, 0.15f, 0.19f);
            _cam.fieldOfView = 30f;
            _cam.nearClipPlane = 0.3f;
            _cam.farClipPlane = 20f;
            _cam.depth = -50f;
            _cam.targetTexture = Texture;

            // Işık
            var lightGo = new GameObject("Avatar3DLight");
            lightGo.transform.SetParent(_root.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(35f, -25f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.shadows = LightShadows.None;

            var mSkin = Mat(Skin);
            var mNose = Mat(NoseSkin);
            var mShirt = Mat(Shirt);
            var mLip = Mat(Lip);
            var mBrow = Mat(BrowColor);
            var mWhite = Mat(EyeWhite);
            var mPupil = Mat(PupilColor);
            var mInside = Mat(MouthInside);
            var mCheek = Mat(Cheek);

            // Vücut
            _torso = Prim(PrimitiveType.Capsule, "Gövde", _root.transform, mShirt);
            _neck = Prim(PrimitiveType.Cylinder, "Boyun", _root.transform, mSkin);
            for (int i = 0; i < 2; i++)
            {
                _shoulderBall[i] = Prim(PrimitiveType.Sphere, "Omuz" + i, _root.transform, mShirt);
                _upper[i] = Prim(PrimitiveType.Cylinder, "ÜstKol" + i, _root.transform, mShirt);
                _elbowBall[i] = Prim(PrimitiveType.Sphere, "Dirsek" + i, _root.transform, mShirt);
                _fore[i] = Prim(PrimitiveType.Cylinder, "ÖnKol" + i, _root.transform, mSkin);
                _wristBall[i] = Prim(PrimitiveType.Sphere, "Bilek" + i, _root.transform, mSkin);
                for (int k = 0; k < LinkCount; k++) _handLink[i][k] = Prim(PrimitiveType.Cylinder, "Parmak" + i + "_" + k, _root.transform, mSkin);
                for (int k = 0; k < PoseFrame.HandPoints; k++) _handJoint[i][k] = Prim(PrimitiveType.Sphere, "Eklem" + i + "_" + k, _root.transform, mSkin);
            }

            // Kafa: yerel yarıçap 1 (genişlik), yükseklik 1,15, derinlik 1. Yüz -z yönüne (kameraya) bakar.
            _head = new GameObject("Kafa").transform;
            _head.SetParent(_root.transform, false);
            var headSphere = Prim(PrimitiveType.Sphere, "KafaKure", _head, mSkin);
            headSphere.localScale = new Vector3(2f, 2.3f, 2f);

            for (int i = 0; i < 2; i++)
            {
                _eyeWhite[i] = Prim(PrimitiveType.Sphere, "GözBeyazı" + i, _head, mWhite);
                _pupil[i] = Prim(PrimitiveType.Sphere, "Gözbebeği" + i, _head, mPupil);
                _lid[i] = Prim(PrimitiveType.Cube, "KapalıGöz" + i, _head, mPupil);
                _brow[i] = Prim(PrimitiveType.Cube, "Kaş" + i, _head, mBrow);
                _cheek[i] = Prim(PrimitiveType.Sphere, "Yanak" + i, _head, mCheek);
            }
            _nose = Prim(PrimitiveType.Sphere, "Burun", _head, mNose);
            _mouthIn = Prim(PrimitiveType.Sphere, "Ağızİçi", _head, mInside);
            for (int j = 0; j < LipPoints; j++)
            {
                _lipTop[j] = Prim(PrimitiveType.Sphere, "ÜstDudak" + j, _head, mLip);
                _lipBottom[j] = Prim(PrimitiveType.Sphere, "AltDudak" + j, _head, mLip);
            }

            Apply(new FaceAvatarState(), null);
        }

        /// <summary>Gösterilmiyorken kamerayı kapatıp işlemciyi rahatlatmak için.</summary>
        public bool Active
        {
            get { return _cam != null && _cam.enabled; }
            set { if (_cam != null) _cam.enabled = value; }
        }

        public void Apply(FaceAvatarState s, AvatarPose3D pose)
        {
            if (pose == null) pose = _default;
            float[] v = s.V;

            ApplyBody(pose);
            ApplyHead(pose, v);
        }

        // ---------------- Vücut ----------------

        private void ApplyBody(AvatarPose3D p)
        {
            Vector3 ls = P(p.Shoulder[0], 0f), rs = P(p.Shoulder[1], 0f);
            Vector3 sm = 0.5f * (ls + rs);

            float dx = rs.x - ls.x, dy = rs.y - ls.y;
            float tilt = Mathf.Atan2(dy * Mathf.Sign(dx == 0f ? 1f : dx), Mathf.Abs(dx)) * Mathf.Rad2Deg;
            _torso.localPosition = new Vector3(sm.x, sm.y - 0.95f, 0.05f);
            _torso.localRotation = Quaternion.Euler(0f, 0f, tilt);
            _torso.localScale = new Vector3(1.2f, 1.1f, 0.6f);

            for (int i = 0; i < 2; i++)
            {
                Vector3 sh = P(p.Shoulder[i], 0f);
                _shoulderBall[i].localPosition = sh;
                _shoulderBall[i].localScale = Vector3.one * 0.32f;

                bool hasE = p.HasElbow[i], hasW = p.HasWrist[i];
                _upper[i].gameObject.SetActive(hasE);
                _elbowBall[i].gameObject.SetActive(hasE);
                _fore[i].gameObject.SetActive(hasW);
                _wristBall[i].gameObject.SetActive(hasW);

                Vector3 el = hasE ? P(p.Elbow[i], -0.10f) : sh;
                Vector3 wr = hasW ? P(p.Wrist[i], -0.45f) : el;
                if (hasE)
                {
                    Link(_upper[i], sh, el, 0.22f);
                    _elbowBall[i].localPosition = el;
                    _elbowBall[i].localScale = Vector3.one * 0.22f;
                }
                if (hasW)
                {
                    Link(_fore[i], el, wr, 0.16f);
                    _wristBall[i].localPosition = wr;
                    _wristBall[i].localScale = Vector3.one * 0.16f;
                }

                bool hand = p.HasHand[i] && hasW;
                for (int k = 0; k < PoseFrame.HandPoints; k++) _handJoint[i][k].gameObject.SetActive(hand);
                for (int k = 0; k < LinkCount; k++) _handLink[i][k].gameObject.SetActive(hand);
                if (!hand) continue;

                for (int k = 0; k < PoseFrame.HandPoints; k++)
                {
                    _handJoint[i][k].localPosition = P(p.Hand[i][k], -0.52f);
                    _handJoint[i][k].localScale = Vector3.one * 0.065f;
                }
                for (int k = 0; k < LinkCount; k++)
                {
                    Vector3 a = P(p.Hand[i][HandLinks[2 * k]], -0.52f);
                    Vector3 b = P(p.Hand[i][HandLinks[2 * k + 1]], -0.52f);
                    Link(_handLink[i][k], a, b, 0.065f);
                }
            }

            Vector3 headPos = P(p.Head, 0f);
            Vector3 neckEnd = new Vector3(headPos.x, headPos.y - p.HeadRadius * 0.85f, 0f);
            Link(_neck, sm, neckEnd, 0.22f);
        }

        // ---------------- Kafa ve yüz ----------------

        private void ApplyHead(AvatarPose3D p, float[] v)
        {
            float r = p.HeadRadius;
            _head.localPosition = new Vector3(p.Head.X, p.Head.Y, 0f);
            _head.localScale = Vector3.one * r;

            // İşaretler 2B avatarla aynı yönde: +yaw yüzü izleyicinin sağına, +pitch aşağıya çevirir.
            float yaw = Mathf.Clamp(v[FaceAvatarState.Yaw] * 0.9f, -45f, 45f);
            float pitch = Mathf.Clamp(v[FaceAvatarState.Pitch] * 0.7f, -35f, 35f);
            float roll = Mathf.Clamp(v[FaceAvatarState.Roll], -35f, 35f);
            _head.localRotation = Quaternion.Euler(-pitch, -yaw, roll);

            float gx = v[FaceAvatarState.GazeX], gy = v[FaceAvatarState.GazeY];
            for (int i = 0; i < 2; i++)
            {
                float sx = i == 0 ? 1f : -1f; // sol taraf = izleyicinin sağı (2B avatarla aynı)

                float open = v[FaceAvatarState.EyeOpenL + i];
                bool shut = open < 0.28f;
                _eyeWhite[i].gameObject.SetActive(!shut);
                _pupil[i].gameObject.SetActive(!shut);
                _lid[i].gameObject.SetActive(shut);
                float oh = Mathf.Clamp(open, 0.3f, 1.5f);
                _eyeWhite[i].localPosition = new Vector3(sx * 0.38f, 0.18f, -0.86f);
                _eyeWhite[i].localScale = new Vector3(0.36f, 0.34f * oh, 0.30f);
                _pupil[i].localPosition = new Vector3(sx * 0.38f + gx * 0.07f, 0.18f + gy * 0.06f, -0.99f);
                _pupil[i].localScale = new Vector3(0.17f, 0.17f * Mathf.Min(1f, oh), 0.10f);
                _lid[i].localPosition = new Vector3(sx * 0.38f, 0.14f, -0.90f);
                _lid[i].localScale = new Vector3(0.34f, 0.04f, 0.06f);

                float bi = v[FaceAvatarState.BrowInL + i], bo = v[FaceAvatarState.BrowOutL + i];
                _brow[i].localPosition = new Vector3(sx * 0.40f, 0.55f + 0.5f * (bi + bo) * 0.14f, -0.80f);
                _brow[i].localRotation = Quaternion.Euler(0f, 0f, -sx * (bi - bo) * 22f);
                _brow[i].localScale = new Vector3(0.36f, 0.07f, 0.07f);
            }

            float smileL = v[FaceAvatarState.SmileL], smileR = v[FaceAvatarState.SmileR];
            float smileAvg = 0.5f * (smileL + smileR);
            float cheek = Mathf.Clamp01((smileAvg - 0.25f) * 2f) * 0.30f;
            for (int i = 0; i < 2; i++)
            {
                float sx = i == 0 ? 1f : -1f;
                _cheek[i].gameObject.SetActive(cheek > 0.02f);
                _cheek[i].localPosition = new Vector3(sx * 0.58f, -0.22f, -0.72f);
                _cheek[i].localScale = new Vector3(cheek, cheek * 0.8f, cheek * 0.4f);
            }

            float sneer = v[FaceAvatarState.Sneer];
            _nose.localPosition = new Vector3(0f, -0.12f + sneer * 0.04f, -0.97f);
            _nose.localScale = Vector3.one * (0.24f * (1f + 0.3f * sneer));

            // Ağız: iki sıra küçük küreden dudaklar, aralarında koyu iç.
            const float baseY = -0.55f;
            float pucker = v[FaceAvatarState.Pucker];
            float halfW = Mathf.Max(0.12f, 0.30f + 0.10f * v[FaceAvatarState.Stretch] + 0.06f * Mathf.Max(0f, smileAvg) - 0.16f * pucker);
            float gap = Mathf.Max(v[FaceAvatarState.MouthOpen] * 0.5f, pucker * 0.22f);
            bool openMouth = gap > 0.05f;
            float lipSize = 0.075f + 0.03f * pucker;

            for (int j = 0; j < LipPoints; j++)
            {
                float t = j / (float)(LipPoints - 1) * 2f - 1f;
                float x = t * halfW;
                float side = x >= 0f ? smileL : smileR;
                float yTop = baseY + side * 0.17f * t * t;
                _lipTop[j].localPosition = new Vector3(x, yTop, SurfaceZ(x, yTop) - 0.01f);
                _lipTop[j].localScale = Vector3.one * lipSize;

                _lipBottom[j].gameObject.SetActive(openMouth);
                if (openMouth)
                {
                    float yLow = yTop - gap * (1f - 0.55f * t * t) - 0.01f;
                    _lipBottom[j].localPosition = new Vector3(x, yLow, SurfaceZ(x, yLow) - 0.01f);
                    _lipBottom[j].localScale = Vector3.one * lipSize;
                }
            }

            _mouthIn.gameObject.SetActive(openMouth);
            if (openMouth)
            {
                float yMid = baseY - gap * 0.5f;
                _mouthIn.localPosition = new Vector3(0f, yMid, SurfaceZ(0f, yMid) + 0.02f);
                _mouthIn.localScale = new Vector3(halfW * 1.9f, gap, 0.10f);
            }
        }

        // ---------------- Yardımcılar ----------------

        private static void RemoveLeftovers(string name)
        {
            GameObject old;
            while ((old = GameObject.Find(name)) != null)
            {
                old.name = "silinecek"; // Destroy kare sonunda çalışır; adı değiştirmezsek döngü hiç bitmez.
                UnityEngine.Object.Destroy(old);
            }
        }

        private static Vector3 P(Pt p, float z)
        {
            return new Vector3(p.X, p.Y, z);
        }

        /// <summary>Kafa elipsoidinin (x, y) noktasındaki yüzey derinliği (yerel, -z kameraya doğru).</summary>
        private static float SurfaceZ(float x, float y)
        {
            float yy = y / 1.15f;
            float t = 1f - x * x - yy * yy;
            return -Mathf.Sqrt(Mathf.Max(0.04f, t));
        }

        /// <summary>İki nokta arasına bir silindir (Unity silindiri: yükseklik 2, çap 1) yerleştirir.</summary>
        private static void Link(Transform t, Vector3 a, Vector3 b, float thickness)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f)
            {
                t.gameObject.SetActive(false);
                return;
            }
            t.gameObject.SetActive(true);
            t.localPosition = 0.5f * (a + b);
            t.localRotation = Quaternion.FromToRotation(Vector3.up, d);
            t.localScale = new Vector3(thickness, len * 0.5f, thickness);
        }

        private Material Mat(Color c)
        {
            Shader sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            var m = new Material(sh);
            m.color = c;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.15f);
            _materials.Add(m);
            return m;
        }

        private static Transform Prim(PrimitiveType type, string name, Transform parent, Material m)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            var col = g.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            g.transform.SetParent(parent, false);
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g.transform;
        }

        public void Dispose()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_camGo != null) UnityEngine.Object.Destroy(_camGo);
            foreach (var m in _materials) if (m != null) UnityEngine.Object.Destroy(m);
            _materials.Clear();
            if (Texture != null)
            {
                Texture.Release();
                UnityEngine.Object.Destroy(Texture);
                Texture = null;
            }
        }
    }
}
