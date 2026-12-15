"""
Duygu başına blendshape verisi toplar (ağırlıkları veriyle ayarlamak için).

Pencerede sırayla bir duygu yazar; hazırlanmanız için 2,5 sn, kayıt için 4 sn verir.
Her duygu 3 tur tekrarlanır (yaklaşık 2,5 dk). Oyundaki gibi ABARTARAK yapın.
Çıktı: Tools/data/<isim>_<zaman>.csv  (görüntü kaydedilmez, sadece 52 sayı)

Kullanım:  python collect_data.py --name ben
Çıkış: q   |   Hazırlığı atla: boşluk
"""
import argparse
import csv
import os
import sys
import time

try:
    import cv2
    import mediapipe as mp
    from mediapipe.tasks import python as mp_python
    from mediapipe.tasks.python import vision
except ImportError as exc:
    sys.exit("Eksik paket: %s" % exc)

HERE = os.path.dirname(os.path.abspath(__file__))
PREP_S, REC_S, ROUNDS = 2.5, 4.0, 3

# (etiket, ekranda yazan ASCII metin)
EMOTIONS = [
    ("neutral", "NOTR - hicbir sey yapma"),
    ("happiness", "MUTLULUK - gulumse / gul"),
    ("anger", "OFKE - kaslarini cat, sinirlen"),
    ("sadness", "UZUNTU - somurt, aglamakli ol"),
    ("surprise", "SASKINLIK - agzin acik, gozler buyuk"),
    ("disgust", "IGRENME - burnunu kirisitir, 'ewww'"),
    ("fear", "KORKU - korkmus gibi, gozler acik"),
]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--name", default="ben")
    ap.add_argument("--camera", type=int, default=0)
    ap.add_argument("--model", default=os.path.join(HERE, "face_landmarker.task"))
    args = ap.parse_args()

    options = vision.FaceLandmarkerOptions(
        base_options=mp_python.BaseOptions(model_asset_path=args.model),
        running_mode=vision.RunningMode.VIDEO,
        output_face_blendshapes=True,
        num_faces=1,
    )
    landmarker = vision.FaceLandmarker.create_from_options(options)
    cap = cv2.VideoCapture(args.camera, cv2.CAP_DSHOW if os.name == "nt" else 0)
    if not cap.isOpened():
        sys.exit("Kamera açılamadı. Köprü (mediapipe_bridge) açıksa önce onu kapatın.")
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, 640)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, 480)

    schedule = []
    for r in range(ROUNDS):
        for label, text in EMOTIONS:
            schedule.append((r + 1, label, text))

    rows, header = [], None
    step, phase, phase_start = 0, "prep", time.time()
    win = "Veri toplama (q: cik, bosluk: hazirligi atla)"

    try:
        while step < len(schedule):
            ok, bgr = cap.read()
            if not ok:
                time.sleep(0.01)
                continue
            bgr = cv2.flip(bgr, 1)
            rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
            res = landmarker.detect_for_video(
                mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb), int(time.monotonic() * 1000))
            found = bool(res.face_blendshapes)

            rnd, label, text = schedule[step]
            elapsed = time.time() - phase_start
            limit = PREP_S if phase == "prep" else REC_S

            if phase == "rec" and found:
                shapes = {c.category_name: c.score for c in res.face_blendshapes[0]}
                if header is None:
                    header = sorted(shapes.keys())
                rows.append([args.name, rnd, label, round(time.time(), 3)] + [round(shapes.get(k, 0.0), 5) for k in header])

            if elapsed >= limit:
                if phase == "prep":
                    phase, phase_start = "rec", time.time()
                else:
                    step += 1
                    phase, phase_start = "prep", time.time()

            color = (0, 200, 255) if phase == "prep" else (0, 0, 255)
            title = ("HAZIRLAN: " if phase == "prep" else "KAYIT: ") + text
            cv2.putText(bgr, title, (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 0.65, color, 2)
            left = max(0.0, limit - elapsed)
            cv2.putText(bgr, "tur %d/%d  adim %d/%d  kalan %.1f sn  yuz: %s" % (
                rnd, ROUNDS, step + 1, len(schedule), left, "var" if found else "YOK"),
                (10, 465), cv2.FONT_HERSHEY_SIMPLEX, 0.55, (255, 255, 255), 1)
            cv2.imshow(win, bgr)
            key = cv2.waitKey(1) & 0xFF
            if key == ord("q"):
                break
            if key == ord(" ") and phase == "prep":
                phase, phase_start = "rec", time.time()
    finally:
        cap.release()
        landmarker.close()
        cv2.destroyAllWindows()

    if not rows or header is None:
        sys.exit("Hiç veri toplanamadı.")
    out_dir = os.path.join(HERE, "data")
    os.makedirs(out_dir, exist_ok=True)
    path = os.path.join(out_dir, "%s_%s.csv" % (args.name, time.strftime("%Y%m%d_%H%M%S")))
    with open(path, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["subject", "round", "label", "t"] + header)
        w.writerows(rows)
    print("Kaydedildi: %s  (%d örnek)" % (path, len(rows)))


if __name__ == "__main__":
    main()
