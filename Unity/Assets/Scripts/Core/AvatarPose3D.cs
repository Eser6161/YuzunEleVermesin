using System;

namespace TabuYuz.Core
{
    /// <summary>İki boyutlu nokta (avatar birimleriyle).</summary>
    public struct Pt
    {
        public float X, Y;

        public Pt(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// 3B avatarın iskeleti: kamera karesindeki vücut/el noktalarının avatar uzayına çevrilmiş hâli.
    /// Birim: omuz genişliği = 1. Orijin: omuzların ortası. +x: izleyicinin sağı, +y: yukarı.
    /// Unity'den bağımsızdır, bu yüzden Unity açılmadan test edilir; Unity tarafı sadece bu sayıları nesnelere uygular.
    /// Taraf indeksleri PoseFrame ile aynı: 0 = sol (omuz 11, bilek 15), 1 = sağ (omuz 12, bilek 16).
    /// </summary>
    public sealed class AvatarPose3D
    {
        public readonly Pt[] Shoulder = new Pt[2];
        public readonly Pt[] Elbow = new Pt[2];
        public readonly Pt[] Wrist = new Pt[2];
        public readonly bool[] HasElbow = new bool[2];
        public readonly bool[] HasWrist = new bool[2];

        public readonly Pt[][] Hand = { new Pt[PoseFrame.HandPoints], new Pt[PoseFrame.HandPoints] };
        public readonly bool[] HasHand = new bool[2];

        /// <summary>Kafanın merkezi ve yarıçapı (avatar birimiyle).</summary>
        public Pt Head;
        public float HeadRadius = 0.45f;

        /// <summary>Gerçek vücut verisi mi, yoksa varsayılan (kollar aşağıda) duruş mu.</summary>
        public bool FromBody;

        /// <summary>Vücut görünmüyorken kullanılan sakin duruş: kollar iki yanda.</summary>
        public static AvatarPose3D Default()
        {
            var p = new AvatarPose3D();
            p.Shoulder[0] = new Pt(-0.5f, 0f);
            p.Shoulder[1] = new Pt(0.5f, 0f);
            p.Elbow[0] = new Pt(-0.62f, -0.75f);
            p.Elbow[1] = new Pt(0.62f, -0.75f);
            p.Wrist[0] = new Pt(-0.66f, -1.4f);
            p.Wrist[1] = new Pt(0.66f, -1.4f);
            for (int i = 0; i < 2; i++)
            {
                p.HasElbow[i] = true;
                p.HasWrist[i] = true;
            }
            p.Head = new Pt(0f, 0.85f);
            p.HeadRadius = 0.45f;
            p.FromBody = false;
            return p;
        }

        /// <summary>
        /// Vücut karesinden avatar iskeleti üretir. Omuzlar görünmüyorsa false döner.
        /// mirror: true ise kamera önizlemesindeki gibi (ayna), false ise karşıdan bakan biri gibi.
        /// </summary>
        public static bool TryFrom(PoseFrame pose, bool mirror, out AvatarPose3D result)
        {
            result = null;
            if (pose == null) return false;
            const float minVis = 0.5f;
            if (pose.Visibility[PoseFrame.LeftShoulder] < minVis || pose.Visibility[PoseFrame.RightShoulder] < minVis) return false;

            float lx = pose.X[PoseFrame.LeftShoulder], ly = pose.Y[PoseFrame.LeftShoulder];
            float rx = pose.X[PoseFrame.RightShoulder], ry = pose.Y[PoseFrame.RightShoulder];
            float midX = 0.5f * (lx + rx), midY = 0.5f * (ly + ry);
            float sw = (float)Math.Sqrt((lx - rx) * (lx - rx) + (ly - ry) * (ly - ry));
            if (sw < 0.02f) return false;

            float sx = mirror ? 1f : -1f;
            var p = new AvatarPose3D();
            p.FromBody = true;

            Func<float, float> mx = x => (x - midX) / sw * sx;
            Func<float, float> my = y => -(y - midY) / sw;

            int[] sh = { PoseFrame.LeftShoulder, PoseFrame.RightShoulder };
            int[] el = { PoseFrame.LeftElbow, PoseFrame.RightElbow };
            int[] wr = { PoseFrame.LeftWrist, PoseFrame.RightWrist };
            for (int i = 0; i < 2; i++)
            {
                p.Shoulder[i] = new Pt(mx(pose.X[sh[i]]), my(pose.Y[sh[i]]));
                p.HasElbow[i] = pose.Visibility[el[i]] >= minVis;
                p.HasWrist[i] = p.HasElbow[i] && pose.Visibility[wr[i]] >= minVis;
                if (p.HasElbow[i]) p.Elbow[i] = new Pt(mx(pose.X[el[i]]), my(pose.Y[el[i]]));
                if (p.HasWrist[i]) p.Wrist[i] = new Pt(mx(pose.X[wr[i]]), my(pose.Y[wr[i]]));

                p.HasHand[i] = pose.HasHand[i];
                if (pose.HasHand[i])
                    for (int k = 0; k < PoseFrame.HandPoints; k++)
                        p.Hand[i][k] = new Pt(mx(pose.HandX[i][k]), my(pose.HandY[i][k]));
            }

            // Kafa: kulakların ortası, yoksa burun.
            if (pose.Visibility[PoseFrame.LeftEar] >= minVis && pose.Visibility[PoseFrame.RightEar] >= minVis)
            {
                float ex1 = mx(pose.X[PoseFrame.LeftEar]), ey1 = my(pose.Y[PoseFrame.LeftEar]);
                float ex2 = mx(pose.X[PoseFrame.RightEar]), ey2 = my(pose.Y[PoseFrame.RightEar]);
                p.Head = new Pt(0.5f * (ex1 + ex2), 0.5f * (ey1 + ey2));
                float earDist = (float)Math.Sqrt((ex1 - ex2) * (ex1 - ex2) + (ey1 - ey2) * (ey1 - ey2));
                // Çizgi film oranı: ifade okunsun diye kafa gerçekte olduğundan biraz büyük.
                p.HeadRadius = Math.Min(0.62f, Math.Max(0.4f, earDist * 0.62f));
            }
            else
            {
                p.Head = new Pt(mx(pose.X[PoseFrame.Nose]), my(pose.Y[PoseFrame.Nose]));
                p.HeadRadius = 0.45f;
            }

            result = p;
            return true;
        }
    }
}
