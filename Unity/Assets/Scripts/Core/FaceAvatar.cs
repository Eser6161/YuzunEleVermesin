using System;

namespace TabuYuz.Core
{
    /// <summary>
    /// Blendshape değerlerini (ARKit/MediaPipe adlarıyla) avatar yüz parametrelerine çevirir ve yumuşatır.
    /// Online'da karşı tarafa video değil bu sayılar gider; avatar bu sayılarla çizilir.
    /// 3D avatara geçildiğinde aynı 52 blendshape doğrudan SkinnedMeshRenderer'a verilebilir.
    /// </summary>
    public sealed class FaceAvatarState
    {
        public const int EyeOpenL = 0, EyeOpenR = 1;
        public const int BrowInL = 2, BrowInR = 3, BrowOutL = 4, BrowOutR = 5;
        public const int MouthOpen = 6, SmileL = 7, SmileR = 8, Pucker = 9, Stretch = 10, Sneer = 11;
        public const int GazeX = 12, GazeY = 13, Yaw = 14, Pitch = 15, Roll = 16;
        public const int Count = 17;

        /// <summary>Yumuşatılmış değerler (çizici bunları okur).</summary>
        public readonly float[] V = new float[Count];
        private readonly float[] _target = new float[Count];
        private double _last = -1;

        /// <summary>Titremeyi önleyen yumuşatma süresi. Küçük = daha canlı, büyük = daha sakin.</summary>
        public float ResponseSeconds = 0.08f;

        public FaceAvatarState()
        {
            V[EyeOpenL] = V[EyeOpenR] = 1f;
        }

        public void Update(double time, BlendshapeFrame f)
        {
            _target[EyeOpenL] = Clamp(1f - 1.2f * f["eyeBlinkLeft"] + 0.6f * f["eyeWideLeft"] - 0.3f * f["eyeSquintLeft"], 0f, 1.6f);
            _target[EyeOpenR] = Clamp(1f - 1.2f * f["eyeBlinkRight"] + 0.6f * f["eyeWideRight"] - 0.3f * f["eyeSquintRight"], 0f, 1.6f);

            _target[BrowInL] = Clamp(f["browInnerUp"] - f["browDownLeft"], -1f, 1f);
            _target[BrowInR] = Clamp(f["browInnerUp"] - f["browDownRight"], -1f, 1f);
            _target[BrowOutL] = Clamp(f["browOuterUpLeft"] - 0.5f * f["browDownLeft"], -1f, 1f);
            _target[BrowOutR] = Clamp(f["browOuterUpRight"] - 0.5f * f["browDownRight"], -1f, 1f);

            _target[MouthOpen] = Clamp(1.3f * f["jawOpen"], 0f, 1f);
            _target[SmileL] = Clamp(f["mouthSmileLeft"] - f["mouthFrownLeft"] - 0.5f * f["mouthShrugLower"], -1f, 1f);
            _target[SmileR] = Clamp(f["mouthSmileRight"] - f["mouthFrownRight"] - 0.5f * f["mouthShrugLower"], -1f, 1f);
            _target[Pucker] = Clamp(Math.Max(f["mouthPucker"], f["mouthFunnel"]), 0f, 1f);
            _target[Stretch] = Clamp(0.5f * (f["mouthStretchLeft"] + f["mouthStretchRight"]), 0f, 1f);
            _target[Sneer] = Clamp(0.5f * (f["noseSneerLeft"] + f["noseSneerRight"]), 0f, 1f);

            float lookL = f["eyeLookOutLeft"] - f["eyeLookInLeft"];
            float lookR = f["eyeLookInRight"] - f["eyeLookOutRight"];
            _target[GazeX] = Clamp(0.5f * (lookL + lookR), -1f, 1f);
            _target[GazeY] = Clamp(0.5f * (f["eyeLookUpLeft"] + f["eyeLookUpRight"] - f["eyeLookDownLeft"] - f["eyeLookDownRight"]), -1f, 1f);

            _target[Yaw] = Clamp(f["headYaw"], -60f, 60f);
            _target[Pitch] = Clamp(f["headPitch"], -60f, 60f);
            _target[Roll] = Clamp(f["headRoll"], -60f, 60f);

            if (_last < 0)
            {
                Array.Copy(_target, V, Count);
            }
            else
            {
                double dt = Math.Max(0.0, time - _last);
                float alpha = 1f - (float)Math.Exp(-dt / Math.Max(1e-3, ResponseSeconds));
                for (int i = 0; i < Count; i++) V[i] += (_target[i] - V[i]) * alpha;
            }
            _last = time;
        }

        private static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }

    /// <summary>
    /// FaceAvatarState'i RGBA piksel tamponuna çizen basit 2D çizici (Unity'den bağımsız).
    /// Tampon satır sırası alttan üste (Unity Texture2D ile aynı): (0,0) sol alt köşe.
    /// Görüntü karşıdan bakan biri gibidir: kişinin SOL gözü resmin SAĞ tarafında.
    /// </summary>
    public sealed class AvatarRenderer
    {
        public readonly int Size;
        public readonly byte[] Pixels;

        public static readonly byte[] Background = { 38, 42, 52, 255 };
        public static readonly byte[] Skin = { 245, 205, 160, 255 };
        public static readonly byte[] Outline = { 90, 60, 40, 255 };
        public static readonly byte[] EyeWhite = { 250, 250, 250, 255 };
        public static readonly byte[] Pupil = { 35, 35, 45, 255 };
        public static readonly byte[] Brow = { 70, 45, 30, 255 };
        public static readonly byte[] Lip = { 170, 60, 60, 255 };
        public static readonly byte[] MouthInside = { 70, 20, 30, 255 };
        public static readonly byte[] Cheek = { 240, 150, 150, 255 };

        private float _scale, _cx, _cy;
        private float _cos = 1f, _sin, _offX, _offY;

        public AvatarRenderer(int size = 200)
        {
            Size = size;
            Pixels = new byte[size * size * 4];
        }

        public static readonly byte[] Shirt = { 70, 110, 180, 255 };
        public static readonly byte[] ShirtDark = { 45, 75, 130, 255 };

        /// <summary>Ayna görüntüsü (kamera önizlemesindeki gibi). false: karşıdan bakan biri gibi.</summary>
        public bool Mirror = true;

        private static readonly int[] HandLinks =
        {
            0, 1, 1, 2, 2, 3, 3, 4, 0, 5, 5, 6, 6, 7, 7, 8, 5, 9, 9, 10, 10, 11, 11, 12,
            9, 13, 13, 14, 14, 15, 15, 16, 13, 17, 0, 17, 17, 18, 18, 19, 19, 20
        };

        /// <summary>Sadece yüz (vücut verisi yoksa).</summary>
        public void Render(FaceAvatarState s)
        {
            Clear(Background);
            DrawFace(s, Size * 0.5f, Size * 0.5f, Size * 0.38f);
        }

        /// <summary>Gövde, kollar, eller ve yüz. Vücut görünmüyorsa sadece yüz çizilir.</summary>
        public void RenderBody(FaceAvatarState face, PoseFrame pose)
        {
            if (pose == null
                || pose.Visibility[PoseFrame.LeftShoulder] < 0.5f
                || pose.Visibility[PoseFrame.RightShoulder] < 0.5f)
            {
                Render(face);
                return;
            }
            Clear(Background);

            float lsx = pose.X[PoseFrame.LeftShoulder], lsy = pose.Y[PoseFrame.LeftShoulder];
            float rsx = pose.X[PoseFrame.RightShoulder], rsy = pose.Y[PoseFrame.RightShoulder];
            float midX = 0.5f * (lsx + rsx), midY = 0.5f * (lsy + rsy);
            float sw = (float)Math.Sqrt((lsx - rsx) * (lsx - rsx) + (lsy - rsy) * (lsy - rsy));
            if (sw < 0.02f)
            {
                Render(face);
                return;
            }
            float k = Size * 0.32f / sw;          // omuz genişliği tuvalin %32'si
            float swPx = sw * k;
            float baseX = Size * 0.5f, baseY = Size * 0.36f; // omuz ortası (alttan)

            Func<float, float> mapX = x => baseX + (x - midX) * k * (Mirror ? 1f : -1f);
            Func<float, float> mapY = y => baseY - (y - midY) * k;

            float lsPx = mapX(lsx), lsPy = mapY(lsy), rsPx = mapX(rsx), rsPy = mapY(rsy);
            float smPx = 0.5f * (lsPx + rsPx), smPy = 0.5f * (lsPy + rsPy);

            // Gövde: omuzlardan aşağı (kalça çoğu web kamerasında görünmez, tuvalin altına uzatılır).
            float bottomY = -swPx;
            LinePx(smPx, smPy - swPx * 0.15f, smPx, bottomY, swPx * 0.42f, ShirtDark);
            LinePx(smPx, smPy - swPx * 0.15f, smPx, bottomY, swPx * 0.38f, Shirt);
            LinePx(lsPx, lsPy, rsPx, rsPy, swPx * 0.14f, Shirt);

            // Kafa konumu: kulakların ortası, yoksa burun.
            float hx, hy;
            // Kafa gerçekten büyük çizilir (çizgi film oranı): oyunda yüz ifadesinin okunması önemli.
            float headScale = swPx * 0.4f;
            if (pose.Visibility[PoseFrame.LeftEar] > 0.5f && pose.Visibility[PoseFrame.RightEar] > 0.5f)
            {
                float lex = mapX(pose.X[PoseFrame.LeftEar]), ley = mapY(pose.Y[PoseFrame.LeftEar]);
                float rex = mapX(pose.X[PoseFrame.RightEar]), rey = mapY(pose.Y[PoseFrame.RightEar]);
                hx = 0.5f * (lex + rex);
                hy = 0.5f * (ley + rey);
                // Kafa genişliği ~ kulaklar arası mesafe: kişiye ve kameraya uzaklığa göre doğru boyut.
                float earDist = (float)Math.Sqrt((lex - rex) * (lex - rex) + (ley - rey) * (ley - rey));
                headScale = Math.Max(swPx * 0.36f, earDist * 0.85f);
            }
            else
            {
                hx = mapX(pose.X[PoseFrame.Nose]);
                hy = mapY(pose.Y[PoseFrame.Nose]);
            }

            // Boyun
            LinePx(smPx, smPy, hx, hy - headScale * 0.5f, swPx * 0.1f, Skin);

            // Kollar: üst kol gömlek, ön kol ten.
            DrawArm(pose, PoseFrame.LeftShoulder, PoseFrame.LeftElbow, PoseFrame.LeftWrist, mapX, mapY, swPx);
            DrawArm(pose, PoseFrame.RightShoulder, PoseFrame.RightElbow, PoseFrame.RightWrist, mapX, mapY, swPx);

            DrawFace(face, hx, hy - headScale * 0.15f, headScale);

            // Eller en üstte (yüzün önüne gelebilir).
            DrawHand(pose, 0, PoseFrame.LeftWrist, mapX, mapY, swPx);
            DrawHand(pose, 1, PoseFrame.RightWrist, mapX, mapY, swPx);
        }

        private void DrawArm(PoseFrame p, int s, int e, int w, Func<float, float> mx, Func<float, float> my, float swPx)
        {
            if (p.Visibility[e] < 0.5f) return;
            float sx = mx(p.X[s]), sy = my(p.Y[s]), ex = mx(p.X[e]), ey = my(p.Y[e]);
            LinePx(sx, sy, ex, ey, swPx * 0.11f, ShirtDark);
            LinePx(sx, sy, ex, ey, swPx * 0.09f, Shirt);
            if (p.Visibility[w] < 0.5f) return;
            float wx = mx(p.X[w]), wy = my(p.Y[w]);
            LinePx(ex, ey, wx, wy, swPx * 0.08f, Outline);
            LinePx(ex, ey, wx, wy, swPx * 0.065f, Skin);
        }

        private void DrawHand(PoseFrame p, int hand, int wristIndex, Func<float, float> mx, Func<float, float> my, float swPx)
        {
            if (p.HasHand[hand])
            {
                float[] xs = p.HandX[hand], ys = p.HandY[hand];
                for (int pass = 0; pass < 2; pass++)
                {
                    float r = pass == 0 ? swPx * 0.035f : swPx * 0.025f;
                    byte[] c = pass == 0 ? Outline : Skin;
                    for (int i = 0; i < HandLinks.Length; i += 2)
                    {
                        int a = HandLinks[i], b = HandLinks[i + 1];
                        LinePx(mx(xs[a]), my(ys[a]), mx(xs[b]), my(ys[b]), r, c);
                    }
                }
            }
            else if (p.Visibility[wristIndex] >= 0.5f)
            {
                float x = mx(p.X[wristIndex]), y = my(p.Y[wristIndex]);
                FillEllipse(x, y, swPx * 0.07f, swPx * 0.07f, Outline);
                FillEllipse(x, y, swPx * 0.06f, swPx * 0.06f, Skin);
            }
        }

        private void LinePx(float ax, float ay, float bx, float by, float r, byte[] c)
        {
            r = Math.Max(0.8f, r);
            float len = (float)Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            int steps = Math.Max(1, (int)Math.Ceiling(len / Math.Max(1f, r * 0.5f)));
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                FillEllipse(ax + (bx - ax) * t, ay + (by - ay) * t, r, r, c);
            }
        }

        /// <summary>Yüzü (cx, cy) piksel merkezine, verilen ölçekte çizer (kafa yarıçapı ~ scale).</summary>
        private void DrawFace(FaceAvatarState s, float cx, float cy, float scale)
        {
            float[] v = s.V;
            _scale = scale;
            _cx = cx;
            _cy = cy;
            double roll = v[FaceAvatarState.Roll] * Math.PI / 180.0;
            _cos = (float)Math.Cos(roll);
            _sin = (float)Math.Sin(roll);
            _offX = v[FaceAvatarState.Yaw] / 40f * 0.22f;
            _offY = -v[FaceAvatarState.Pitch] / 40f * 0.18f;

            // Kafa (dış çizgi + ten), yüz özelliklerinden daha az kayar: derinlik hissi.
            float hx, hy;
            ToPixel(0f, 0f, 0.4f, out hx, out hy);
            FillEllipse(hx, hy, 0.89f * _scale, 1.04f * _scale, Outline);
            FillEllipse(hx, hy, 0.85f * _scale, 1.0f * _scale, Skin);

            float smile = 0.5f * (v[FaceAvatarState.SmileL] + v[FaceAvatarState.SmileR]);
            if (smile > 0.35f)
            {
                byte[] cheek = Blend(Skin, Cheek, Math.Min(1f, (smile - 0.35f) * 2f));
                Disc(0.5f, -0.18f, 0.11f, cheek);
                Disc(-0.5f, -0.18f, 0.11f, cheek);
            }

            DrawEye(0.33f, v[FaceAvatarState.EyeOpenL], v);
            DrawEye(-0.33f, v[FaceAvatarState.EyeOpenR], v);

            DrawBrow(1f, v[FaceAvatarState.BrowInL], v[FaceAvatarState.BrowOutL]);
            DrawBrow(-1f, v[FaceAvatarState.BrowInR], v[FaceAvatarState.BrowOutR]);

            // Burun ve iğrenmede burun kırışıklıkları.
            Line(0.0f, 0.12f, 0.05f, -0.12f, 0.025f, Outline);
            Line(0.05f, -0.12f, -0.03f, -0.14f, 0.025f, Outline);
            float sneer = v[FaceAvatarState.Sneer];
            if (sneer > 0.2f)
            {
                Line(0.1f, 0.02f, 0.16f, -0.06f, 0.02f, Outline);
                Line(-0.1f, 0.02f, -0.16f, -0.06f, 0.02f, Outline);
            }

            DrawMouth(v);
        }

        /// <summary>Test ve hata ayıklama için: (x, y) pikselinin RGBA değeri (y alttan).</summary>
        public byte[] GetPixel(int x, int y)
        {
            int i = (y * Size + x) * 4;
            return new[] { Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3] };
        }

        /// <summary>Yüz koordinatındaki bir noktanın piksel konumu (test için; son çizilen yüze göre).</summary>
        public void FacePointToPixel(float x, float y, out float px, out float py)
        {
            ToPixel(x, y, 1f, out px, out py);
        }

        /// <summary>Son çizilen yüzün merkezi ve ölçeği (test için).</summary>
        public float LastFaceX { get { return _cx; } }
        public float LastFaceY { get { return _cy; } }
        public float LastFaceScale { get { return _scale; } }

        private void DrawEye(float x, float open, float[] v)
        {
            const float y = 0.2f;
            float ry = Math.Max(0.012f, 0.09f * open);
            float px, py;
            ToPixel(x, y, 1f, out px, out py);
            if (open > 0.25f)
            {
                FillEllipse(px, py, 0.14f * _scale, ry * _scale, EyeWhite);
                float gx = x + 0.06f * v[FaceAvatarState.GazeX];
                float gy = y + 0.04f * v[FaceAvatarState.GazeY];
                Disc(gx, gy, Math.Min(0.055f, ry), Pupil);
            }
            else
            {
                Line(x - 0.14f, y, x + 0.14f, y, 0.022f, Outline);
            }
        }

        private void DrawBrow(float side, float inner, float outer)
        {
            const float baseY = 0.4f;
            Line(side * 0.13f, baseY + 0.12f * inner, side * 0.5f, baseY + 0.1f * outer, 0.04f, Brow);
        }

        private void DrawMouth(float[] v)
        {
            const float baseY = -0.45f;
            float smileL = v[FaceAvatarState.SmileL], smileR = v[FaceAvatarState.SmileR];
            float pucker = v[FaceAvatarState.Pucker];
            float halfW = 0.26f + 0.08f * v[FaceAvatarState.Stretch] + 0.05f * Math.Max(0f, 0.5f * (smileL + smileR)) - 0.14f * pucker;
            if (halfW < 0.08f) halfW = 0.08f;
            float open = 0.3f * v[FaceAvatarState.MouthOpen] + 0.06f * pucker;

            float lx = halfW, ly = baseY + 0.19f * smileL;
            float rx = -halfW, ry = baseY + 0.19f * smileR;
            float cornerMid = 0.5f * (ly + ry);
            float upperMidY = cornerMid + 0.015f + 0.25f * (baseY - cornerMid) + 0.5f * open * 0.3f;
            float lowerMidY = cornerMid - 0.015f + 0.25f * (baseY - cornerMid) - open;

            // Açık ağzın içi: üst ve alt dudak eğrileri arası doldurulur.
            const int n = 48;
            if (open > 0.02f)
            {
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n;
                    float ux, uy, bx, by;
                    BezierThrough(lx, ly, 0f, upperMidY, rx, ry, t, out ux, out uy);
                    BezierThrough(lx, ly, 0f, lowerMidY, rx, ry, t, out bx, out by);
                    Line(ux, uy, bx, by, 0.02f, MouthInside);
                }
            }
            DrawCurve(lx, ly, 0f, upperMidY, rx, ry, 0.03f, Lip);
            DrawCurve(lx, ly, 0f, lowerMidY, rx, ry, 0.03f, Lip);
        }

        private void DrawCurve(float x0, float y0, float mx, float my, float x2, float y2, float thick, byte[] c)
        {
            const int n = 24;
            float px, py;
            BezierThrough(x0, y0, mx, my, x2, y2, 0f, out px, out py);
            for (int i = 1; i <= n; i++)
            {
                float x, y;
                BezierThrough(x0, y0, mx, my, x2, y2, i / (float)n, out x, out y);
                Line(px, py, x, y, thick, c);
                px = x;
                py = y;
            }
        }

        /// <summary>Uçları (x0,y0)-(x2,y2) olan ve t=0.5'te (mx,my)'den geçen ikinci derece eğri.</summary>
        private static void BezierThrough(float x0, float y0, float mx, float my, float x2, float y2, float t, out float x, out float y)
        {
            float cx = 2f * mx - 0.5f * (x0 + x2);
            float cy = 2f * my - 0.5f * (y0 + y2);
            float u = 1f - t;
            x = u * u * x0 + 2f * u * t * cx + t * t * x2;
            y = u * u * y0 + 2f * u * t * cy + t * t * y2;
        }

        // ---------- Temel çizim (yüz koordinatı: kafa merkezi 0,0; kafa yarıçapı ~1) ----------

        private void ToPixel(float x, float y, float offsetFactor, out float px, out float py)
        {
            float rx = x * _cos - y * _sin;
            float ry = x * _sin + y * _cos;
            px = _cx + (rx + _offX * offsetFactor) * _scale;
            py = _cy + (ry + _offY * offsetFactor) * _scale;
        }

        private void Disc(float x, float y, float r, byte[] c)
        {
            float px, py;
            ToPixel(x, y, 1f, out px, out py);
            FillEllipse(px, py, r * _scale, r * _scale, c);
        }

        private void Line(float x0, float y0, float x1, float y1, float thick, byte[] c)
        {
            float ax, ay, bx, by;
            ToPixel(x0, y0, 1f, out ax, out ay);
            ToPixel(x1, y1, 1f, out bx, out by);
            float r = Math.Max(0.8f, thick * _scale * 0.5f);
            float len = (float)Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            int steps = Math.Max(1, (int)Math.Ceiling(len));
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                FillEllipse(ax + (bx - ax) * t, ay + (by - ay) * t, r, r, c);
            }
        }

        private void FillEllipse(float cx, float cy, float rx, float ry, byte[] c)
        {
            if (rx <= 0f || ry <= 0f) return;
            int x0 = Math.Max(0, (int)Math.Floor(cx - rx));
            int x1 = Math.Min(Size - 1, (int)Math.Ceiling(cx + rx));
            int y0 = Math.Max(0, (int)Math.Floor(cy - ry));
            int y1 = Math.Min(Size - 1, (int)Math.Ceiling(cy + ry));
            float irx = 1f / (rx * rx), iry = 1f / (ry * ry);
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - cy;
                float dy2 = dy * dy * iry;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx;
                    if (dx * dx * irx + dy2 <= 1f) SetPixel(x, y, c);
                }
            }
        }

        private void SetPixel(int x, int y, byte[] c)
        {
            int i = (y * Size + x) * 4;
            Pixels[i] = c[0];
            Pixels[i + 1] = c[1];
            Pixels[i + 2] = c[2];
            Pixels[i + 3] = c[3];
        }

        private void Clear(byte[] c)
        {
            for (int i = 0; i < Pixels.Length; i += 4)
            {
                Pixels[i] = c[0];
                Pixels[i + 1] = c[1];
                Pixels[i + 2] = c[2];
                Pixels[i + 3] = c[3];
            }
        }

        private static byte[] Blend(byte[] a, byte[] b, float t)
        {
            var r = new byte[4];
            for (int i = 0; i < 4; i++) r[i] = (byte)(a[i] + (b[i] - a[i]) * t);
            return r;
        }
    }
}
