"""
Webcam -> MediaPipe (yüz + vücut + eller) -> sayılar -> Unity (UDP, 127.0.0.1).

Kullanım:
    python mediapipe_bridge.py                 # varsayılan kamera 0, port 52100
    python mediapipe_bridge.py --camera 1      # başka kamera
    python mediapipe_bridge.py --preview       # kamera görüntüsü + algılanan noktalar (q ile çık)
    python mediapipe_bridge.py --no-body       # sadece yüz (daha hızlı)

Gönderilen paket (düz JSON):
    52 blendshape (mouthSmileLeft...), headYaw/headPitch/headRoll,
    vücut: p{i}x, p{i}y, p{i}v  (i=0..32, görüntü koordinatı 0..1, v=görünürlük)
    eller: lh{i}x, lh{i}y (vücudun sol bileğindeki el), rh{i}x, rh{i}y (sağ bilekteki el), i=0..20
Görüntü yalnızca bu bilgisayarda işlenir; Unity'ye sadece sayılar gider, video kaydedilmez.
"""
import argparse
import json
import math
import os
import socket
import sys
import time

try:
    import cv2
    import mediapipe as mp
    from mediapipe.tasks import python as mp_python
    from mediapipe.tasks.python import vision
except ImportError as exc:  # pragma: no cover
    sys.exit(
        "Eksik paket: %s\nÇözüm: pip install mediapipe opencv-python\n"
        "(Python 3.14'te kurulamazsa Python 3.12 kullanın, README'ye bakın.)" % exc
    )

HERE = os.path.dirname(os.path.abspath(__file__))
FACE_MODEL = os.path.join(HERE, "face_landmarker.task")
POSE_MODEL = os.path.join(HERE, "pose_landmarker_lite.task")
HAND_MODEL = os.path.join(HERE, "hand_landmarker.task")

HAND_LINKS = [(0, 1), (1, 2), (2, 3), (3, 4), (0, 5), (5, 6), (6, 7), (7, 8), (5, 9), (9, 10), (10, 11), (11, 12),
              (9, 13), (13, 14), (14, 15), (15, 16), (13, 17), (0, 17), (17, 18), (18, 19), (19, 20)]
POSE_LINKS = [(11, 12), (11, 13), (13, 15), (12, 14), (14, 16), (11, 23), (12, 24), (23, 24)]


def head_angles(matrix):
    """4x4 yüz dönüşüm matrisinden kafa açıları (derece). Avatarın kafasını döndürmek için."""
    r = [[float(matrix[i][j]) for j in range(3)] for i in range(3)]
    pitch = math.degrees(math.atan2(r[2][1], r[2][2]))
    yaw = math.degrees(math.atan2(-r[2][0], math.hypot(r[2][1], r[2][2])))
    roll = math.degrees(math.atan2(r[1][0], r[0][0]))
    return {"headYaw": round(yaw, 1), "headPitch": round(pitch, 1), "headRoll": round(roll, 1)}


def assign_hands(pose, hands):
    """Her eli vücuttaki en yakın bileğe bağla: 'lh' = sol bilek (15), 'rh' = sağ bilek (16).
    Vücut yoksa elin görüntüdeki yerine göre (solda/sağda) karar verilir."""
    slots = {}
    if pose is not None:
        wrists = {"lh": (pose[15].x, pose[15].y), "rh": (pose[16].x, pose[16].y)}
        pairs = []
        for idx, h in enumerate(hands):
            for slot, (wx, wy) in wrists.items():
                pairs.append((math.hypot(h[0].x - wx, h[0].y - wy), idx, slot))
        used_h, used_s = set(), set()
        for _, idx, slot in sorted(pairs):
            if idx not in used_h and slot not in used_s:
                slots[slot] = hands[idx]
                used_h.add(idx)
                used_s.add(slot)
    else:
        for h in sorted(hands, key=lambda hh: hh[0].x)[:2]:
            slots["rh" if "rh" not in slots and h[0].x < 0.5 else "lh"] = h
    return slots


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--camera", type=int, default=0)
    ap.add_argument("--port", type=int, default=52100)
    ap.add_argument("--model", default=FACE_MODEL)
    ap.add_argument("--preview", action="store_true")
    ap.add_argument("--no-body", action="store_true")
    args = ap.parse_args()

    if not os.path.exists(args.model):
        sys.exit("Model dosyası yok: %s\nREADME'deki indirme adımına bakın." % args.model)

    face = vision.FaceLandmarker.create_from_options(vision.FaceLandmarkerOptions(
        base_options=mp_python.BaseOptions(model_asset_path=args.model),
        running_mode=vision.RunningMode.VIDEO,
        output_face_blendshapes=True,
        output_facial_transformation_matrixes=True,
        num_faces=1,
    ))

    pose_lm = hand_lm = None
    body = not args.no_body and os.path.exists(POSE_MODEL) and os.path.exists(HAND_MODEL)
    if body:
        pose_lm = vision.PoseLandmarker.create_from_options(vision.PoseLandmarkerOptions(
            base_options=mp_python.BaseOptions(model_asset_path=POSE_MODEL),
            running_mode=vision.RunningMode.VIDEO,
            num_poses=1,
        ))
        hand_lm = vision.HandLandmarker.create_from_options(vision.HandLandmarkerOptions(
            base_options=mp_python.BaseOptions(model_asset_path=HAND_MODEL),
            running_mode=vision.RunningMode.VIDEO,
            num_hands=2,
        ))
    elif not args.no_body:
        print("Vücut/el modelleri bulunamadı, sadece yüz gönderilecek.")

    cap = cv2.VideoCapture(args.camera, cv2.CAP_DSHOW if os.name == "nt" else 0)
    if not cap.isOpened():
        sys.exit("Kamera açılamadı (kamera numarası: %d). --camera ile başka numara deneyin." % args.camera)
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, 640)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, 480)

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    target = ("127.0.0.1", args.port)

    print("Çalışıyor (%s). Unity'de Play'e basın. Durdurmak için Ctrl+C (önizlemede q)." % ("yüz+vücut+eller" if body else "sadece yüz"))
    frames, t0 = 0, time.time()
    last_ts = 0
    try:
        while True:
            ok, bgr = cap.read()
            if not ok:
                time.sleep(0.01)
                continue
            bgr = cv2.flip(bgr, 1)  # ayna görüntüsü, doğal hissettirir
            rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
            image = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)
            ts = max(last_ts + 1, int(time.monotonic() * 1000))
            last_ts = ts

            result = face.detect_for_video(image, ts)
            found = bool(result.face_blendshapes)
            pose = None
            hands = []
            if body:
                pr = pose_lm.detect_for_video(image, ts)
                if pr.pose_landmarks:
                    pose = pr.pose_landmarks[0]
                hr = hand_lm.detect_for_video(image, ts)
                hands = list(hr.hand_landmarks or [])

            if found:
                packet = {c.category_name: round(c.score, 4) for c in result.face_blendshapes[0]}
                if result.facial_transformation_matrixes:
                    packet.update(head_angles(result.facial_transformation_matrixes[0]))
                if pose is not None:
                    for i, lm in enumerate(pose):
                        packet["p%dx" % i] = round(lm.x, 4)
                        packet["p%dy" % i] = round(lm.y, 4)
                        packet["p%dv" % i] = round(lm.visibility or 0.0, 2)
                for slot, h in assign_hands(pose, hands).items():
                    for i, lm in enumerate(h):
                        packet["%s%dx" % (slot, i)] = round(lm.x, 4)
                        packet["%s%dy" % (slot, i)] = round(lm.y, 4)
                sock.sendto(json.dumps(packet).encode("utf-8"), target)

            frames += 1
            if frames % 60 == 0:
                fps = frames / (time.time() - t0)
                print("%.0f FPS, yüz %s, vücut %s, el %d" % (fps, "var" if found else "YOK", "var" if pose else "yok", len(hands)))
                frames, t0 = 0, time.time()

            if args.preview:
                h_, w_ = bgr.shape[:2]
                if pose is not None:
                    for a, b in POSE_LINKS:
                        if (pose[a].visibility or 0) > 0.5 and (pose[b].visibility or 0) > 0.5:
                            cv2.line(bgr, (int(pose[a].x * w_), int(pose[a].y * h_)), (int(pose[b].x * w_), int(pose[b].y * h_)), (255, 200, 0), 2)
                for hand in hands:
                    for a, b in HAND_LINKS:
                        cv2.line(bgr, (int(hand[a].x * w_), int(hand[a].y * h_)), (int(hand[b].x * w_), int(hand[b].y * h_)), (0, 255, 255), 1)
                cv2.putText(bgr, "yuz: %s  vucut: %s  el: %d" % ("var" if found else "YOK", "var" if pose else "yok", len(hands)), (10, 30),
                            cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 255, 0) if found else (0, 0, 255), 2)
                cv2.imshow("Yuzun Ele Vermesin - kopru", bgr)
                if cv2.waitKey(1) & 0xFF == ord("q"):
                    break
    except KeyboardInterrupt:
        pass
    finally:
        cap.release()
        face.close()
        if pose_lm:
            pose_lm.close()
        if hand_lm:
            hand_lm.close()
        cv2.destroyAllWindows()


if __name__ == "__main__":
    main()
