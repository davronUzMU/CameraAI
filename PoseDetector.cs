using CvSize = OpenCvSharp.Size;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CameraApplication
{
    /// <summary>
    /// YOLOv8n-pose modeli orqali 17 ta skelet nuqtasini aniqlaydi.
    /// Holat aniqlash (O'tirgan/Tik/Yurib) va bosh yo'nalish (+1/0/-1) ham shu sinfda.
    ///
    /// Keypoint indekslari:
    ///   0=Burun,  1=ChapKoz,  2=OngKoz,  3=ChapQuloq, 4=OngQuloq
    ///   5=ChapYelka, 6=OngYelka, 7=ChapTirsak, 8=OngTirsak
    ///   9=ChapBilek, 10=OngBilek, 11=ChapSon, 12=OngSon
    ///   13=ChapTiz, 14=OngTiz, 15=ChapTovon, 16=OngTovon
    /// </summary>
    public class PoseDetector : IDisposable
    {
        private InferenceSession _session;
        private readonly int _inputW = 640;
        private readonly int _inputH = 640;

        private const float CONF_THRESHOLD = 0.4f;
        private const float KP_CONF_MIN = 0.3f;  // Keypoint minimal ishonch
        private const float IOU_THRESHOLD = 0.45f;

        // ==================== KEYPOINT INDEKSLARI ====================
        public static class KP
        {
            public const int Nose = 0;
            public const int LEye = 1;
            public const int REye = 2;
            public const int LEar = 3;
            public const int REar = 4;
            public const int LShoulder = 5;
            public const int RShoulder = 6;
            public const int LElbow = 7;
            public const int RElbow = 8;
            public const int LWrist = 9;
            public const int RWrist = 10;
            public const int LHip = 11;
            public const int RHip = 12;
            public const int LKnee = 13;
            public const int RKnee = 14;
            public const int LAnkle = 15;
            public const int RAnkle = 16;
        }

        // ==================== KEYPOINT KLASSI ====================
        public class Keypoint
        {
            public float X { get; set; }
            public float Y { get; set; }
            public float Conf { get; set; }
            public bool IsValid => Conf >= KP_CONF_MIN;
        }

        // ==================== POSE NATIJA KLASSI ====================
        public class PoseResult
        {
            public Rect BBox { get; set; }
            public float Confidence { get; set; }
            public Keypoint[] Keypoints { get; set; } = new Keypoint[17];

            public Keypoint Get(int idx) => Keypoints[idx];

            // ============================================================
            // BOSH YO'NALISHINI ANIQLASH
            //
            // Qaytaradi:
            //  +1 = To'g'ri qarayapti (ikki quloq ko'rinadi, burun markazda)
            //   0 = Qisman yon (bitta quloq ko'rinadi — transition)
            //  -1 = Yon/orqa qarayapti (quloqlar ko'rinmaydi)
            //
            // Nima uchun quloqlar?
            //   - To'g'ri: ikki quloq ham ko'rinadi
            //   - Yon:     faqat bir quloq ko'rinadi
            //   - Orqa:    hech qaysi quloq ko'rinmaydi
            // ============================================================
            public int GetHeadDirection()
            {
                //var nose = Get(KP.Nose);
                //var lEar = Get(KP.LEar);
                //var rEar = Get(KP.REar);
                //var lEye = Get(KP.LEye);
                //var rEye = Get(KP.REye);

                //bool hasLEar = lEar.IsValid;
                //bool hasREar = rEar.IsValid;
                //bool hasNose = nose.IsValid;

                //// ============================================
                //// 1. IKKI QULOQ HAM KO'RINADI → TO'G'RI
                //// ============================================
                //if (hasLEar && hasREar)
                //{
                //    // Qo'shimcha tekshiruv: burun ikki quloq o'rtasidami?
                //    if (hasNose)
                //    {
                //        float earMidX = (lEar.X + rEar.X) / 2f;
                //        float earSpan = Math.Abs(rEar.X - lEar.X);
                //        float noseDiff = Math.Abs(nose.X - earMidX);

                //        // Burun quloqlar o'rtasidan juda chetga chiqmagan bo'lsin
                //        if (earSpan > 0 && noseDiff / earSpan < 0.4f)
                //            return 1; // ✅ To'g'ri qarayapti

                //        // Burun juda yon — qisman yon deyamiz
                //        return 0;
                //    }
                //    // Burun ko'rinmasa ham ikki quloq bo'lsa — to'g'ri deyamiz
                //    return 1;
                //}

                //// ============================================
                //// 2. FAQAT BITTA QULOQ KO'RINADI → YON (transition)
                //// ============================================
                //if (hasLEar || hasREar)
                //{
                //    // Ko'z ham tekshiramiz — agar ikki ko'z ko'rinsa to'g'ri
                //    if (lEye.IsValid && rEye.IsValid)
                //        return 1; // Ikki ko'z ko'rinsa to'g'ri deyamiz

                //    return 0; // Transition holati
                //}

                //// ============================================
                //// 3. HECH QAYSI QULOQ KO'RINMAYDI
                //// ============================================
                //// Ko'zlar bor bo'lsa — frontal (quloqlar yashiringan bo'lishi mumkin)
                //if (lEye.IsValid && rEye.IsValid)
                //{
                //    if (hasNose)
                //    {
                //        // Ko'z va burun barchasi ko'rinsa — to'g'ri
                //        float eyeMidX = (lEye.X + rEye.X) / 2f;
                //        float eyeSpan = Math.Abs(rEye.X - lEye.X);
                //        float noseDiff = Math.Abs(nose.X - eyeMidX);

                //        if (eyeSpan > 0 && noseDiff / eyeSpan < 0.35f)
                //            return 1;
                //    }
                //    return 0; // Ko'zlar bor lekin quloq yo'q — qisman yon
                //}

                //// Hech narsa ko'rinmaydi → orqa yoki to'liq yon
                //return -1;

                var nose = Get(KP.Nose);
                var lEar = Get(KP.LEar);
                var rEar = Get(KP.REar);
                var lEye = Get(KP.LEye);
                var rEye = Get(KP.REye);

                bool hasNose = nose.IsValid;
                bool hasLEar = lEar.IsValid;
                bool hasREar = rEar.IsValid;
                bool hasLEye = lEye.IsValid;
                bool hasREye = rEye.IsValid;

                int earCount = (hasLEar ? 1 : 0) + (hasREar ? 1 : 0);
                int eyeCount = (hasLEye ? 1 : 0) + (hasREye ? 1 : 0);

                // ───────────────────────────────────────────────
                // 1. Ikkita quloq ko‘rinsa → deyarli har doim to‘g‘ri
                // ───────────────────────────────────────────────
                if (earCount == 2)
                {
                    if (hasNose)
                    {
                        float midX = (lEar.X + rEar.X) / 2f;
                        float earSpan = Math.Abs(rEar.X - lEar.X);
                        float noseOff = Math.Abs(nose.X - midX);

                        if (earSpan > 0.001f && noseOff / earSpan < 0.35f)
                            return 1;   // burun o‘rtada → to‘g‘ri
                    }
                    return 1;           // burun yo‘q bo‘lsa ham ikki quloq → to‘g‘ri
                }

                // ───────────────────────────────────────────────
                // 2. Bitta quloq + bitta ko‘z + burun → klassik yon
                // ───────────────────────────────────────────────
                if (earCount == 1 && eyeCount == 1 && hasNose)
                {
                    // Qo‘shimcha: qaysi tomonda ekanligini tekshirish mumkin (ixtiyoriy)
                    // bool lookingLeft  = hasLEar && hasLEye;
                    // bool lookingRight = hasREar && hasREye;

                    return 0;   // aniq yon (profile / ¾)
                }

                // ───────────────────────────────────────────────
                // 3. Ikkita ko‘z bor, lekin burun yo‘q → pastga yoki yuqoriga (qizil holat)
                // ───────────────────────────────────────────────
                if (eyeCount == 2 && !hasNose)
                {
                    // Bu holat ko‘pincha bosh pastga egilgan yoki juda yuqoriga qaragan bo‘ladi
                    // yoki yuz niqoblangan / burun yopilgan
                    return -1;
                }

                // ───────────────────────────────────────────────
                // 4. Ikkita ko‘z + burun bor, quloq yo‘q → ko‘pincha to‘g‘ri (yuz oldinda)
                // ───────────────────────────────────────────────
                if (eyeCount == 2 && hasNose)
                {
                    float midX = (lEye.X + rEye.X) / 2f;
                    float eyeSpan = Math.Abs(rEye.X - lEye.X);
                    float noseOff = Math.Abs(nose.X - midX);

                    if (eyeSpan > 0.001f && noseOff / eyeSpan < 0.32f)
                        return 1;       // burun joyida → to‘g‘ri

                    return 0;           // burun biroz chetda → qisman yon
                }

                // ───────────────────────────────────────────────
                // Qolgan holatlar (ko‘z ham, quloq ham kam yoki yo‘q)
                // ───────────────────────────────────────────────
                if (eyeCount >= 1 || earCount >= 1)
                {
                    return 0;           // qisman yon / transition
                }

                // Hech narsa deyarli ko‘rinmaydi
                return -1;
            }

            // ============================================================
            // ODAM HOLATINI ANIQLASH
            // Kamera burchagi va masofadan MUSTAQIL ishlaydi.
            // ============================================================
            public string GetState()
            {
                var lShoulder = Get(KP.LShoulder);
                var rShoulder = Get(KP.RShoulder);
                var lHip = Get(KP.LHip);
                var rHip = Get(KP.RHip);
                var lKnee = Get(KP.LKnee);
                var rKnee = Get(KP.RKnee);
                var lAnkle = Get(KP.LAnkle);
                var rAnkle = Get(KP.RAnkle);

                bool hasShoulders = lShoulder.IsValid || rShoulder.IsValid;
                bool hasHips = lHip.IsValid || rHip.IsValid;
                bool hasKnees = lKnee.IsValid || rKnee.IsValid;
                bool hasAnkles = lAnkle.IsValid || rAnkle.IsValid;

                // Nuqtalar yo'q — BBox ratio fallback
                if (!hasShoulders || !hasHips)
                {
                    float r = (float)BBox.Height / Math.Max(BBox.Width, 1);
                    if (r < 1.1f) return "O'tirgan";
                    if (r > 1.6f) return "Tik";
                    return "Yurib";
                }

                float shoulderY = AvgY(lShoulder, rShoulder);
                float hipY = AvgY(lHip, rHip);
                float bboxH = Math.Max(BBox.Height, 1f);
                float torsoRatio = (hipY - shoulderY) / bboxH;

                // O'tirgan: tiz va son bir xil balandlikda
                if (hasKnees && hasHips)
                {
                    float kneeY = AvgY(lKnee, rKnee);
                    float kneeToHipRatio = Math.Abs(kneeY - hipY) / bboxH;
                    if (kneeToHipRatio < 0.15f)
                        return "O'tirgan";
                }

                // O'tirgan: torso kichik (yelka-son yaqin)
                if (torsoRatio < 0.18f)
                    return "O'tirgan";

                // Yurib: chap/o'ng tiz Y farqi katta
                if (lKnee.IsValid && rKnee.IsValid)
                {
                    float kneeDiff = Math.Abs(lKnee.Y - rKnee.Y) / bboxH;
                    if (kneeDiff > 0.08f)
                        return "Yurib";
                }

                // Yurib: tovon Y farqi
                if (lAnkle.IsValid && rAnkle.IsValid)
                {
                    float ankleDiff = Math.Abs(lAnkle.Y - rAnkle.Y) / bboxH;
                    if (ankleDiff > 0.06f)
                        return "Yurib";
                }

                return "Tik";
            }

            private static float AvgY(Keypoint a, Keypoint b)
            {
                if (a.IsValid && b.IsValid) return (a.Y + b.Y) / 2f;
                if (a.IsValid) return a.Y;
                return b.Y;
            }
        }

        // ==================== KONSTRUKTOR ====================

        public PoseDetector(string modelPath)
        {
            var opts = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
            };
            _session = new InferenceSession(modelPath, opts);
        }

        // ==================== DETECT ====================

        public List<PoseResult> Detect(Mat frame, float confThreshold = 0.4f)
        {
            var tensor = Preprocess(frame);
            var inputs = new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor("images", tensor)
            };

            using var results = _session.Run(inputs);
            var output = results.First().AsEnumerable<float>().ToArray();
            return ParseOutput(output, frame.Width, frame.Height, confThreshold);
        }

        // ==================== PARSE OUTPUT ====================

        private List<PoseResult> ParseOutput(float[] output, int imgW, int imgH, float conf)
        {
            var detections = new List<PoseResult>();
            int nd = 8400;

            for (int i = 0; i < nd; i++)
            {
                float score = output[i + nd * 4];
                if (score < conf) continue;

                float cx = output[i];
                float cy = output[i + nd];
                float w = output[i + nd * 2];
                float h = output[i + nd * 3];

                float x1 = Math.Max(0, (cx - w / 2) * imgW / _inputW);
                float y1 = Math.Max(0, (cy - h / 2) * imgH / _inputH);
                float x2 = Math.Min(imgW, (cx + w / 2) * imgW / _inputW);
                float y2 = Math.Min(imgH, (cy + h / 2) * imgH / _inputH);

                if (x2 <= x1 || y2 <= y1) continue;

                var kps = new Keypoint[17];
                for (int k = 0; k < 17; k++)
                {
                    int baseIdx = i + nd * (5 + k * 3);
                    kps[k] = new Keypoint
                    {
                        X = output[baseIdx] * imgW / _inputW,
                        Y = output[baseIdx + nd] * imgH / _inputH,
                        Conf = output[baseIdx + nd * 2]
                    };
                }

                detections.Add(new PoseResult
                {
                    BBox = new Rect((int)x1, (int)y1, (int)(x2 - x1), (int)(y2 - y1)),
                    Confidence = score,
                    Keypoints = kps
                });
            }

            return ApplyNMS(detections);
        }

        // ==================== NMS ====================

        private List<PoseResult> ApplyNMS(List<PoseResult> dets)
        {
            var result = new List<PoseResult>();
            var sorted = dets.OrderByDescending(d => d.Confidence).ToList();

            while (sorted.Count > 0)
            {
                var best = sorted[0];
                result.Add(best);
                sorted.RemoveAt(0);
                sorted = sorted.Where(d => IoU(best.BBox, d.BBox) < IOU_THRESHOLD).ToList();
            }
            return result;
        }

        private float IoU(Rect a, Rect b)
        {
            var ins = a.Intersect(b);
            if (ins.Width <= 0 || ins.Height <= 0) return 0;
            float ia = ins.Width * ins.Height;
            float ua = a.Width * a.Height + b.Width * b.Height - ia;
            return ua > 0 ? ia / ua : 0;
        }

        // ==================== PREPROCESS ====================

        private DenseTensor<float> Preprocess(Mat frame)
        {
            using var resized = new Mat();
            Cv2.Resize(frame, resized, new CvSize(_inputW, _inputH));
            var tensor = new DenseTensor<float>(new[] { 1, 3, _inputH, _inputW });

            for (int y = 0; y < _inputH; y++)
                for (int x = 0; x < _inputW; x++)
                {
                    var p = resized.At<Vec3b>(y, x);
                    tensor[0, 0, y, x] = p.Item2 / 255f;
                    tensor[0, 1, y, x] = p.Item1 / 255f;
                    tensor[0, 2, y, x] = p.Item0 / 255f;
                }
            return tensor;
        }

        public void Dispose() => _session?.Dispose();
    }
}