//using Microsoft.ML.OnnxRuntime;
//using Microsoft.ML.OnnxRuntime.Tensors;
//using OpenCvSharp;
//using System;
//using System.Collections.Generic;
//using System.Linq;

//namespace CameraApplication
//{
//    public class YOLODetector : IDisposable
//    {
//        private InferenceSession _inferenceSession;
//        private readonly int _inputWidth = 640;
//        private readonly int _inputHeight = 640;

//        // ==================== TRACKING ====================

//        private class TrackedPerson
//        {
//            public int Id { get; set; }
//            public Rect LastBBox { get; set; }
//            public string LastState { get; set; } = "";
//            public DateTime FirstSeenTime { get; set; } = DateTime.Now;

//            // Harakatsizlik
//            public DateTime LastActiveTime { get; set; } = DateTime.Now;
//            public bool IsInactive { get; set; } = false;

//            // Bosh yo'nalish tracking
//            public DateTime LookingAwayStart { get; set; } = DateTime.Now;
//            public bool IsCurrentlyAway { get; set; } = false;
//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;

//            // Frame counter — tez o'zgarishlarni filtrlash
//            public int FrontalFrameCount { get; set; } = 0;
//            public int AwayFrameCount { get; set; } = 0;

//            public PointF LastCenter => new PointF(
//                LastBBox.X + LastBBox.Width / 2f,
//                LastBBox.Y + LastBBox.Height / 2f
//            );
//        }

//        private List<TrackedPerson> _trackedPersons = new();
//        private int _nextPersonId = 1;

//        private const float INACTIVE_TIMEOUT_SECONDS = 30f;
//        private const float LOOKING_AWAY_TIMEOUT_SECONDS = 30f;
//        private const float MATCH_DISTANCE_THRESHOLD = 80f;
//        private const float MOVEMENT_THRESHOLD = 15f;

//        // Ketma-ket necha frame kerak holatni o'zgartirish uchun           8/3
//        private const int REQUIRED_AWAY_FRAMES = 5;  // Yon/orqaga o'tish (sekinroq)
//        private const int REQUIRED_FRONTAL_FRAMES = 2;  // To'g'riga qaytish (tezroq)

//        public YOLODetector(string modelPath)
//        {
//            var opts = new SessionOptions
//            {
//                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
//            };
//            _inferenceSession = new InferenceSession(modelPath, opts);
//        }

//        // ==================== DETECT ====================

//        public List<Detection> Detect(Mat frame, float confThreshold = 0.4f,
//            List<FaceDetector.FaceResult> faces = null,
//            FaceDetector faceDetector = null)
//        {
//            var inputTensor = PreprocessImage(frame);
//            var inputs = new List<NamedOnnxValue>
//            {
//                NamedOnnxValue.CreateFromTensor("images", inputTensor)
//            };

//            using var results = _inferenceSession.Run(inputs);
//            var output = results.First().AsEnumerable<float>().ToArray();
//            var detections = ParseOutput(output, frame.Width, frame.Height, confThreshold);

//            UpdateTracking(detections, faces, faceDetector);

//            return detections;
//        }

//        // ==================== TRACKING LOGIC ====================

//        //private void UpdateTracking(List<Detection> detections,
//        //    List<FaceDetector.FaceResult> faces,
//        //    FaceDetector faceDetector)
//        //{
//        //    var personDets = detections.Where(d => d.ClassId == 0).ToList();
//        //    var matchedIds = new HashSet<int>();

//        //    foreach (var det in personDets)
//        //    {
//        //        var center = new PointF(
//        //            det.BBox.X + det.BBox.Width / 2f,
//        //            det.BBox.Y + det.BBox.Height / 2f
//        //        );

//        //        TrackedPerson best = null;
//        //        float bestDist = MATCH_DISTANCE_THRESHOLD;

//        //        foreach (var tp in _trackedPersons)
//        //        {
//        //            if (matchedIds.Contains(tp.Id)) continue;
//        //            float d = Dist(center, tp.LastCenter);
//        //            if (d < bestDist) { bestDist = d; best = tp; }
//        //        }

//        //        if (best != null)
//        //        {
//        //            // ============================================
//        //            // 1. HARAKAT / INACTIVE
//        //            // ============================================
//        //            float movement = Dist(center, best.LastCenter);
//        //            string newState = GetPersonState(det.BBox);
//        //            bool moving = movement > MOVEMENT_THRESHOLD;
//        //            bool stChanged = newState != best.LastState &&
//        //                              (newState == "Tik" || newState == "Yurib");

//        //            if (moving || stChanged)
//        //            {
//        //                best.LastActiveTime = DateTime.Now;
//        //                best.IsInactive = false;
//        //            }
//        //            else
//        //            {
//        //                double sec = (DateTime.Now - best.LastActiveTime).TotalSeconds;
//        //                best.IsInactive = sec >= INACTIVE_TIMEOUT_SECONDS;
//        //            }

//        //            // ============================================
//        //            // 2. BOSH YO'NALISH
//        //            //
//        //            // CheckFrontal uch holatdan biri qaytaradi:
//        //            //   +1 = To'g'ri qarayapti (yuz topildi + IsFrontal=true)
//        //            //    0 = Noma'lum (yuz topildi lekin qisman yon, transition)
//        //            //   -1 = Yon/orqa qarayapti (yuz topilmadi yoki IsFrontal=false)
//        //            // ============================================
//        //            int headDir = CheckHeadDirection(faces, faceDetector, det.BBox);

//        //            if (headDir == 1)
//        //            {
//        //                // ✅ TO'G'RI QARAYAPTI
//        //                best.AwayFrameCount = 0;
//        //                best.FrontalFrameCount = Math.Min(best.FrontalFrameCount + 1, REQUIRED_FRONTAL_FRAMES);

//        //                if (best.FrontalFrameCount >= REQUIRED_FRONTAL_FRAMES)
//        //                {
//        //                    // TO'LIQ RESET — qizildan chiqish
//        //                    best.IsCurrentlyAway = false;
//        //                    best.IsLookingAway = false;
//        //                    best.LookingAwaySeconds = 0f;
//        //                    best.LookingAwayStart = DateTime.Now;
//        //                }
//        //            }
//        //            else if (headDir == -1)
//        //            {
//        //                // ❌ YON/ORQA QARAYAPTI
//        //                best.FrontalFrameCount = 0;
//        //                best.AwayFrameCount = Math.Min(best.AwayFrameCount + 1, REQUIRED_AWAY_FRAMES);

//        //                if (best.AwayFrameCount >= REQUIRED_AWAY_FRAMES)
//        //                {
//        //                    if (!best.IsCurrentlyAway)
//        //                    {
//        //                        best.LookingAwayStart = DateTime.Now;
//        //                        best.IsCurrentlyAway = true;
//        //                    }

//        //                    double awaySec = (DateTime.Now - best.LookingAwayStart).TotalSeconds;
//        //                    best.LookingAwaySeconds = (float)awaySec;
//        //                    best.IsLookingAway = awaySec >= LOOKING_AWAY_TIMEOUT_SECONDS;
//        //                }
//        //            }
//        //            // headDir == 0 → hech narsa o'zgarmaydi (avvalgi holat saqlanadi)

//        //            // ============================================
//        //            // 3. TRACK YANGILASH
//        //            // ============================================
//        //            best.LastBBox = det.BBox;
//        //            best.LastState = newState;
//        //            matchedIds.Add(best.Id);

//        //            det.TrackId = best.Id;
//        //            det.IsInactive = best.IsInactive;
//        //            det.InactiveSeconds = (float)(DateTime.Now - best.LastActiveTime).TotalSeconds;
//        //            det.IsLookingAway = best.IsLookingAway;
//        //            det.LookingAwaySeconds = best.LookingAwaySeconds;
//        //        }
//        //        else
//        //        {
//        //            // Yangi odam
//        //            var np = new TrackedPerson
//        //            {
//        //                Id = _nextPersonId++,
//        //                LastBBox = det.BBox,
//        //                LastState = GetPersonState(det.BBox),
//        //                LastActiveTime = DateTime.Now,
//        //                LookingAwayStart = DateTime.Now,
//        //                IsCurrentlyAway = false,
//        //                IsLookingAway = false,
//        //                LookingAwaySeconds = 0f,
//        //                FrontalFrameCount = 0,
//        //                AwayFrameCount = 0,
//        //                FirstSeenTime = DateTime.Now
//        //            };
//        //            _trackedPersons.Add(np);
//        //            matchedIds.Add(np.Id);

//        //            det.TrackId = np.Id;
//        //            det.IsInactive = false;
//        //            det.IsLookingAway = false;
//        //            det.LookingAwaySeconds = 0f;
//        //        }
//        //    }

//        //    _trackedPersons.RemoveAll(tp =>
//        //        !matchedIds.Contains(tp.Id) &&
//        //        (DateTime.Now - tp.LastActiveTime).TotalSeconds > 5);
//        //}

//        private void UpdateTracking(List<Detection> detections, List<FaceDetector.FaceResult> faces, FaceDetector faceDetector)
//        {
//            var personDets = detections.Where(d => d.ClassId == 0).ToList();
//            var matchedIds = new HashSet<int>();

//            foreach (var det in personDets)
//            {
//                var center = new PointF(
//                    det.BBox.X + det.BBox.Width / 2f,
//                    det.BBox.Y + det.BBox.Height / 2f
//                );

//                TrackedPerson best = null;
//                float bestDist = MATCH_DISTANCE_THRESHOLD;

//                // 1. OLDINGI KADRDAN MOSINI TOPISH
//                foreach (var tp in _trackedPersons)
//                {
//                    if (matchedIds.Contains(tp.Id)) continue;
//                    float d = Dist(center, tp.LastCenter);
//                    if (d < bestDist) { bestDist = d; best = tp; }
//                }

//                if (best != null)
//                {
//                    // ============================================
//                    // A. HARAKAT / INACTIVE HISOBI
//                    // ============================================
//                    float movement = Dist(center, best.LastCenter);
//                    string newState = GetPersonState(det.BBox);
//                    bool moving = movement > MOVEMENT_THRESHOLD;
//                    bool stChanged = newState != best.LastState && (newState == "Tik" || newState == "Yurib");

//                    if (moving || stChanged)
//                    {
//                        best.LastActiveTime = DateTime.Now;
//                        best.IsInactive = false;
//                    }
//                    else
//                    {
//                        double sec = (DateTime.Now - best.LastActiveTime).TotalSeconds;
//                        best.IsInactive = sec >= INACTIVE_TIMEOUT_SECONDS;
//                    }

//                    // ============================================
//                    // B. BOSH YO'NALISHI (LOOKING AWAY) - TO'G'RILANGAN VERSIYA
//                    // ============================================
//                    int headDir = CheckHeadDirection(faces, faceDetector, det.BBox);

//                    // FRAME COUNTERLARNI BOSHQARISH
//                    if (headDir == 1) // ✅ TO'G'RI QARAYAPTI
//                    {
//                        // To'g'ri qarash hisoblagichini oshir, yon qarashni to'xtat
//                        best.FrontalFrameCount++;
//                        best.AwayFrameCount = 0; // Yonga qarash hisoblagichini tozalash

//                        // MUHIM: Agar yetarli frontal frame yig'ilsa, qizildan chiqarish
//                        if (best.FrontalFrameCount >= REQUIRED_FRONTAL_FRAMES)
//                        {
//                            best.IsCurrentlyAway = false;
//                            best.IsLookingAway = false;
//                            best.LookingAwaySeconds = 0f;
//                        }
//                    }
//                    else if (headDir == -1) // ❌ YONGA / ORQAGA QARAYAPTI
//                    {
//                        // Yonga qarash hisoblagichini oshir, frontalni to'xtat
//                        best.AwayFrameCount++;
//                        best.FrontalFrameCount = 0; // To'g'ri qarash hisoblagichini tozalash

//                        if (best.AwayFrameCount >= REQUIRED_AWAY_FRAMES)
//                        {
//                            if (!best.IsCurrentlyAway)
//                            {
//                                best.LookingAwayStart = DateTime.Now;
//                                best.IsCurrentlyAway = true;
//                            }

//                            double awaySec = (DateTime.Now - best.LookingAwayStart).TotalSeconds;
//                            best.LookingAwaySeconds = (float)awaySec;
//                            best.IsLookingAway = awaySec >= LOOKING_AWAY_TIMEOUT_SECONDS;
//                        }
//                    }
//                    // headDir == 0 bo'lsa (yuz topilgan lekin qisman yon) - hech narsa o'zgarmaydi
//                    // Bu holda avvalgi holat saqlanadi

//                    // Frame counterlarni cheklash (juda katta bo'lib ketmasligi uchun)
//                    best.FrontalFrameCount = Math.Min(best.FrontalFrameCount, REQUIRED_FRONTAL_FRAMES + 5);
//                    best.AwayFrameCount = Math.Min(best.AwayFrameCount, REQUIRED_AWAY_FRAMES + 5);

//                    // ============================================
//                    // C. MA'LUMOTLARNI SINXRONLASH (TRACK YANGILASH)
//                    // ============================================
//                    best.LastBBox = det.BBox;
//                    best.LastState = newState;
//                    matchedIds.Add(best.Id);

//                    // Det obyekti (ekranda chiziladigan) ma'lumotlarini yangilash
//                    det.TrackId = best.Id;
//                    det.IsInactive = best.IsInactive;
//                    det.InactiveSeconds = (float)(DateTime.Now - best.LastActiveTime).TotalSeconds;
//                    det.IsLookingAway = best.IsLookingAway;
//                    det.LookingAwaySeconds = best.LookingAwaySeconds;
//                }
//                else
//                {
//                    // YANGI ODAM QO'SHISH
//                    var np = new TrackedPerson
//                    {
//                        Id = _nextPersonId++,
//                        LastBBox = det.BBox,
//                        LastState = GetPersonState(det.BBox),
//                        LastActiveTime = DateTime.Now,
//                        LookingAwayStart = DateTime.Now,
//                        IsCurrentlyAway = false,
//                        IsLookingAway = false,
//                        LookingAwaySeconds = 0f,
//                        FrontalFrameCount = 0,
//                        AwayFrameCount = 0,
//                        FirstSeenTime = DateTime.Now
//                    };
//                    _trackedPersons.Add(np);
//                    matchedIds.Add(np.Id);

//                    det.TrackId = np.Id;
//                    det.IsInactive = false;
//                    det.IsLookingAway = false;
//                    det.LookingAwaySeconds = 0f;
//                }
//            }

//            // KADRDAN CHIQIB KETGANLARNI TOZALASH (5 soniya ko'rinmasa o'chirish)
//            _trackedPersons.RemoveAll(tp => !matchedIds.Contains(tp.Id) &&
//                                           (DateTime.Now - tp.LastActiveTime).TotalSeconds > 5);
//        }

//        /// <summary>
//        /// Odam BBox uchun bosh yo'nalishini aniqlaydi.
//        ///
//        /// Qaytaradi:
//        ///  +1 = To'g'ri qarayapti (yuz topildi va IsFrontal=true)
//        ///   0 = Noma'lum / o'tish holati (yuz topildi lekin qisman yon)
//        ///  -1 = Yon/orqa qarayapti (yuz topilmadi yoki IsFrontal=false)
//        ///
//        /// Nima uchun 3 qiymat?
//        /// YuNet faqat frontal yuzlarni detect qiladi.
//        /// Profil (yon) yuzlarda yuz UMUMAN topilmaydi.
//        /// Shuning uchun:
//        ///   - Yuz topildi + IsFrontal=true  → +1 (to'g'ri)
//        ///   - Yuz topildi + IsFrontal=false → 0  (qisman yon, noma'lum)
//        ///   - Yuz topilmadi                 → -1 (yon yoki orqa)
//        /// </summary>
//        private static int CheckHeadDirection(
//            List<FaceDetector.FaceResult> faces,
//            FaceDetector faceDetector,
//            Rect personBbox)
//        {
//            // FaceDetector mavjud bo'lmasa — ignore (har doim to'g'ri)
//            if (faces == null || faceDetector == null) return 1;

//            var face = faceDetector.FindFaceInPersonRegion(faces, personBbox);

//            if (face == null)
//            {
//                // Yuz topilmadi → yon yoki orqa
//                return -1;
//            }

//            if (face.IsFrontal)
//            {
//                // Yuz topildi va to'g'ri qarayapti
//                return 1;
//            }
//            else
//            {
//                // Yuz topildi lekin qisman yon (transition holati)
//                // Avvalgi holatni saqlaymiz → 0 qaytaramiz
//                return 0;
//            }
//        }

//        private static float Dist(PointF a, PointF b)
//        {
//            float dx = a.X - b.X, dy = a.Y - b.Y;
//            return (float)Math.Sqrt(dx * dx + dy * dy);
//        }

//        private static string GetPersonState(Rect bbox)
//        {
//            float ratio = (float)bbox.Height / Math.Max(bbox.Width, 1);
//            if (ratio < 1.2f) return "O'tirgan";
//            if (ratio > 2.2f) return "Tik";
//            return "Yurib";
//        }

//        // ==================== ROW DETECTION ====================

//        public static List<List<Detection>> GroupIntoRows(
//            List<Detection> personDetections, float rowTolerance = 0.15f)
//        {
//            if (!personDetections.Any()) return new();

//            var sorted = personDetections
//                .OrderBy(d => d.BBox.Y + d.BBox.Height / 2f)
//                .ToList();

//            var rows = new List<List<Detection>>();
//            var currentRow = new List<Detection> { sorted[0] };

//            for (int i = 1; i < sorted.Count; i++)
//            {
//                float prevY = sorted[i - 1].BBox.Y + sorted[i - 1].BBox.Height / 2f;
//                float currY = sorted[i].BBox.Y + sorted[i].BBox.Height / 2f;
//                float avgH = (sorted[i - 1].BBox.Height + sorted[i].BBox.Height) / 2f;
//                float thr = avgH * rowTolerance + 30f;

//                if (Math.Abs(currY - prevY) <= thr)
//                    currentRow.Add(sorted[i]);
//                else
//                {
//                    rows.Add(currentRow);
//                    currentRow = new List<Detection> { sorted[i] };
//                }
//            }
//            rows.Add(currentRow);
//            return rows;
//        }

//        // ==================== PREPROCESSING ====================

//        private DenseTensor<float> PreprocessImage(Mat frame)
//        {
//            using var resized = new Mat();
//            Cv2.Resize(frame, resized, new OpenCvSharp.Size(_inputWidth, _inputHeight));
//            var tensor = new DenseTensor<float>(new[] { 1, 3, _inputHeight, _inputWidth });

//            for (int y = 0; y < _inputHeight; y++)
//                for (int x = 0; x < _inputWidth; x++)
//                {
//                    var p = resized.At<Vec3b>(y, x);
//                    tensor[0, 0, y, x] = p.Item2 / 255f;
//                    tensor[0, 1, y, x] = p.Item1 / 255f;
//                    tensor[0, 2, y, x] = p.Item0 / 255f;
//                }
//            return tensor;
//        }

//        private List<Detection> ParseOutput(float[] output, int imgW, int imgH, float conf)
//        {
//            var dets = new List<Detection>();
//            int nd = 8400, nc = 80;

//            for (int i = 0; i < nd; i++)
//            {
//                float x = output[i], y = output[i + nd],
//                      w = output[i + nd * 2], h = output[i + nd * 3];

//                float maxScore = 0; int cls = 0;
//                for (int c = 0; c < nc; c++)
//                {
//                    float s = output[i + nd * (4 + c)];
//                    if (s > maxScore) { maxScore = s; cls = c; }
//                }
//                if (maxScore < conf) continue;

//                float x1 = Math.Max(0, (x - w / 2) * imgW / _inputWidth);
//                float y1 = Math.Max(0, (y - h / 2) * imgH / _inputHeight);
//                float x2 = Math.Min(imgW, (x + w / 2) * imgW / _inputWidth);
//                float y2 = Math.Min(imgH, (y + h / 2) * imgH / _inputHeight);

//                if (x2 <= x1 || y2 <= y1) continue;

//                dets.Add(new Detection
//                {
//                    ClassId = cls,
//                    Confidence = maxScore,
//                    BBox = new Rect((int)x1, (int)y1, (int)(x2 - x1), (int)(y2 - y1))
//                });
//            }
//            return ApplyNMS(dets);
//        }

//        private List<Detection> ApplyNMS(List<Detection> dets, float iouThr = 0.45f)
//        {
//            var result = new List<Detection>();
//            var sorted = dets.OrderByDescending(d => d.Confidence).ToList();
//            while (sorted.Count > 0)
//            {
//                var best = sorted[0]; result.Add(best); sorted.RemoveAt(0);
//                sorted = sorted.Where(d => d.ClassId != best.ClassId
//                    || IoU(best.BBox, d.BBox) < iouThr).ToList();
//            }
//            return result;
//        }

//        private float IoU(Rect a, Rect b)
//        {
//            var ins = a.Intersect(b);
//            if (ins.Width <= 0 || ins.Height <= 0) return 0;
//            float ia = ins.Width * ins.Height;
//            float ua = a.Width * a.Height + b.Width * b.Height - ia;
//            return ua > 0 ? ia / ua : 0;
//        }

//        public void Dispose() => _inferenceSession?.Dispose();

//        // ==================== DETECTION CLASS ====================

//        public class Detection
//        {
//            public int ClassId { get; set; }
//            public float Confidence { get; set; }
//            public Rect BBox { get; set; }

//            public int TrackId { get; set; }
//            public bool IsInactive { get; set; } = false;
//            public float InactiveSeconds { get; set; } = 0f;

//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;

//            public int RowIndex { get; set; } = -1;

//            public string GetPersonState()
//            {
//                if (ClassId != 0) return "";
//                float r = (float)BBox.Height / Math.Max(BBox.Width, 1);
//                if (r < 1.2f) return "O'tirgan";
//                if (r > 2.2f) return "Tik";
//                return "Yurib";
//            }
//        }
//    }
//}








//using Microsoft.ML.OnnxRuntime;
//using Microsoft.ML.OnnxRuntime.Tensors;
//using OpenCvSharp;
//using System;
//using System.Collections.Generic;
//using System.Linq;

//namespace CameraApplication
//{
//    public class YOLODetector : IDisposable
//    {
//        private InferenceSession _inferenceSession;
//        private readonly int _inputWidth = 640;
//        private readonly int _inputHeight = 640;

//        // ==================== TRACKING ====================

//        private class TrackedPerson
//        {
//            public int Id { get; set; }
//            public Rect LastBBox { get; set; }
//            public string LastState { get; set; } = "";
//            public DateTime FirstSeenTime { get; set; } = DateTime.Now;

//            // Harakatsizlik
//            public DateTime LastActiveTime { get; set; } = DateTime.Now;
//            public bool IsInactive { get; set; } = false;

//            // Bosh yo'nalish tracking
//            public DateTime LookingAwayStart { get; set; } = DateTime.Now;
//            public bool IsCurrentlyAway { get; set; } = false;
//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;

//            // Frame counter — tez o'zgarishlarni filtrlash
//            public int FrontalFrameCount { get; set; } = 0;
//            public int AwayFrameCount { get; set; } = 0;

//            public PointF LastCenter => new PointF(
//                LastBBox.X + LastBBox.Width / 2f,
//                LastBBox.Y + LastBBox.Height / 2f
//            );
//        }

//        private List<TrackedPerson> _trackedPersons = new();
//        private int _nextPersonId = 1;

//        // ✅ QIZILGA TUSHGANDAN AYNAN 20 SEKUND O'TGACH RESET
//        // null = hozirda hech kim qizilda emas
//        private DateTime? _redAlertStart = null;
//        private const float RED_ALERT_RESET_DELAY = 10f;

//        private const float INACTIVE_TIMEOUT_SECONDS = 30f;
//        private const float LOOKING_AWAY_TIMEOUT_SECONDS = 30f;
//        private const float MATCH_DISTANCE_THRESHOLD = 80f;
//        private const float MOVEMENT_THRESHOLD = 15f;

//        // Ketma-ket necha frame kerak holatni o'zgartirish uchun
//        private const int REQUIRED_AWAY_FRAMES = 5;     // Yon/orqaga o'tish (sekinroq)
//        private const int REQUIRED_FRONTAL_FRAMES = 2;  // To'g'riga qaytish (tezroq)

//        public YOLODetector(string modelPath)
//        {
//            var opts = new SessionOptions
//            {
//                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
//            };
//            _inferenceSession = new InferenceSession(modelPath, opts);
//        }

//        // ==================== DETECT ====================

//        public List<Detection> Detect(Mat frame, float confThreshold = 0.4f,
//            List<FaceDetector.FaceResult> faces = null,
//            FaceDetector faceDetector = null)
//        {
//            var inputTensor = PreprocessImage(frame);
//            var inputs = new List<NamedOnnxValue>
//            {
//                NamedOnnxValue.CreateFromTensor("images", inputTensor)
//            };

//            using var results = _inferenceSession.Run(inputs);
//            var output = results.First().AsEnumerable<float>().ToArray();
//            var detections = ParseOutput(output, frame.Width, frame.Height, confThreshold);

//            UpdateTracking(detections, faces, faceDetector);

//            return detections;
//        }

//        // ==================== TRACKING LOGIC ====================

//        private void UpdateTracking(List<Detection> detections, List<FaceDetector.FaceResult> faces, FaceDetector faceDetector)
//        {
//            // ✅ QIZILGA TUSHGANDAN AYNAN 20 SEKUND O'TGACH TRACKING RESET
//            // Mantiq:
//            //   - Birorta odam qizilga tushsa → timerni boshlaymiz
//            //   - 20 sekund o'tsa → barcha tracking tozalanadi (odam yangi boshlanadi)
//            //   - Hech kim qizilda bo'lmasa → timerni tozalaymiz
//            //   - Video yozishga (_videoWriter) hech qanday ta'sir qilmaydi!
//            bool anyRedAlert = _trackedPersons.Any(tp => tp.IsLookingAway || tp.IsInactive);

//            if (anyRedAlert)
//            {
//                if (_redAlertStart == null)
//                {
//                    _redAlertStart = DateTime.Now;
//                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Qizil alert boshlandi. 20 sekunddan keyin reset.");
//                }

//                if ((DateTime.Now - _redAlertStart.Value).TotalSeconds >= RED_ALERT_RESET_DELAY)
//                {
//                    _trackedPersons.Clear();
//                    _nextPersonId = 1;
//                    _redAlertStart = null;
//                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Tracking reset qilindi (qizil 20 sek).");
//                }
//            }
//            else
//            {
//                _redAlertStart = null;
//            }

//            var personDets = detections.Where(d => d.ClassId == 0).ToList();
//            var matchedIds = new HashSet<int>();

//            foreach (var det in personDets)
//            {
//                var center = new PointF(
//                    det.BBox.X + det.BBox.Width / 2f,
//                    det.BBox.Y + det.BBox.Height / 2f
//                );

//                TrackedPerson best = null;
//                float bestDist = MATCH_DISTANCE_THRESHOLD;

//                // 1. OLDINGI KADRDAN MOSINI TOPISH
//                foreach (var tp in _trackedPersons)
//                {
//                    if (matchedIds.Contains(tp.Id)) continue;
//                    float d = Dist(center, tp.LastCenter);
//                    if (d < bestDist) { bestDist = d; best = tp; }
//                }

//                if (best != null)
//                {
//                    // ============================================
//                    // A. HARAKAT / INACTIVE HISOBI
//                    // ============================================
//                    float movement = Dist(center, best.LastCenter);
//                    string newState = GetPersonState(det.BBox);
//                    bool moving = movement > MOVEMENT_THRESHOLD;
//                    bool stChanged = newState != best.LastState && (newState == "Tik" || newState == "Yurib");

//                    if (moving || stChanged)
//                    {
//                        best.LastActiveTime = DateTime.Now;
//                        best.IsInactive = false;
//                    }
//                    else
//                    {
//                        double sec = (DateTime.Now - best.LastActiveTime).TotalSeconds;
//                        best.IsInactive = sec >= INACTIVE_TIMEOUT_SECONDS;
//                    }

//                    // ============================================
//                    // B. BOSH YO'NALISHI (LOOKING AWAY)
//                    // ============================================
//                    int headDir = CheckHeadDirection(faces, faceDetector, det.BBox);

//                    if (headDir == 1) // ✅ TO'G'RI QARAYAPTI
//                    {
//                        best.FrontalFrameCount++;
//                        best.AwayFrameCount = 0;

//                        if (best.FrontalFrameCount >= REQUIRED_FRONTAL_FRAMES)
//                        {
//                            best.IsCurrentlyAway = false;
//                            best.IsLookingAway = false;
//                            best.LookingAwaySeconds = 0f;
//                            best.LookingAwayStart = DateTime.Now;
//                        }
//                    }
//                    else if (headDir == -1) // ❌ YONGA / ORQAGA QARAYAPTI
//                    {
//                        best.AwayFrameCount++;
//                        best.FrontalFrameCount = 0;

//                        if (best.AwayFrameCount >= REQUIRED_AWAY_FRAMES)
//                        {
//                            if (!best.IsCurrentlyAway)
//                            {
//                                best.LookingAwayStart = DateTime.Now;
//                                best.IsCurrentlyAway = true;
//                            }

//                            double awaySec = (DateTime.Now - best.LookingAwayStart).TotalSeconds;
//                            best.LookingAwaySeconds = (float)awaySec;
//                            best.IsLookingAway = awaySec >= LOOKING_AWAY_TIMEOUT_SECONDS;
//                        }
//                    }
//                    // headDir == 0 bo'lsa — avvalgi holat saqlanadi

//                    // Frame counterlarni cheklash
//                    best.FrontalFrameCount = Math.Min(best.FrontalFrameCount, REQUIRED_FRONTAL_FRAMES + 5);
//                    best.AwayFrameCount = Math.Min(best.AwayFrameCount, REQUIRED_AWAY_FRAMES + 5);

//                    // ============================================
//                    // C. TRACK YANGILASH
//                    // ============================================
//                    best.LastBBox = det.BBox;
//                    best.LastState = newState;
//                    matchedIds.Add(best.Id);

//                    det.TrackId = best.Id;
//                    det.IsInactive = best.IsInactive;
//                    det.InactiveSeconds = (float)(DateTime.Now - best.LastActiveTime).TotalSeconds;
//                    det.IsLookingAway = best.IsLookingAway;
//                    det.LookingAwaySeconds = best.LookingAwaySeconds;
//                }
//                else
//                {
//                    // YANGI ODAM QO'SHISH
//                    var np = new TrackedPerson
//                    {
//                        Id = _nextPersonId++,
//                        LastBBox = det.BBox,
//                        LastState = GetPersonState(det.BBox),
//                        LastActiveTime = DateTime.Now,
//                        LookingAwayStart = DateTime.Now,
//                        IsCurrentlyAway = false,
//                        IsLookingAway = false,
//                        LookingAwaySeconds = 0f,
//                        FrontalFrameCount = 0,
//                        AwayFrameCount = 0,
//                        FirstSeenTime = DateTime.Now
//                    };
//                    _trackedPersons.Add(np);
//                    matchedIds.Add(np.Id);

//                    det.TrackId = np.Id;
//                    det.IsInactive = false;
//                    det.IsLookingAway = false;
//                    det.LookingAwaySeconds = 0f;
//                }
//            }

//            // KADRDAN CHIQIB KETGANLARNI TOZALASH (5 soniya ko'rinmasa o'chirish)
//            _trackedPersons.RemoveAll(tp => !matchedIds.Contains(tp.Id) &&
//                                           (DateTime.Now - tp.LastActiveTime).TotalSeconds > 5);
//        }

//        /// <summary>
//        /// Odam BBox uchun bosh yo'nalishini aniqlaydi.
//        ///
//        /// Qaytaradi:
//        ///  +1 = To'g'ri qarayapti (yuz topildi va IsFrontal=true)
//        ///   0 = Noma'lum / o'tish holati (yuz topildi lekin qisman yon)
//        ///  -1 = Yon/orqa qarayapti (yuz topilmadi yoki IsFrontal=false)
//        /// </summary>
//        private static int CheckHeadDirection(
//            List<FaceDetector.FaceResult> faces,
//            FaceDetector faceDetector,
//            Rect personBbox)
//        {
//            if (faces == null || faceDetector == null) return 1;

//            var face = faceDetector.FindFaceInPersonRegion(faces, personBbox);

//            if (face == null)
//                return -1;

//            if (face.IsFrontal)
//                return 1;
//            else
//                return 0;
//        }

//        private static float Dist(PointF a, PointF b)
//        {
//            float dx = a.X - b.X, dy = a.Y - b.Y;
//            return (float)Math.Sqrt(dx * dx + dy * dy);
//        }

//        private static string GetPersonState(Rect bbox)
//        {
//            float ratio = (float)bbox.Height / Math.Max(bbox.Width, 1);
//            if (ratio < 1.2f) return "O'tirgan";
//            if (ratio > 2.2f) return "Tik";
//            return "Yurib";
//        }

//        // ==================== ROW DETECTION ====================

//        public static List<List<Detection>> GroupIntoRows(
//            List<Detection> personDetections, float rowTolerance = 0.15f)
//        {
//            if (!personDetections.Any()) return new();

//            var sorted = personDetections
//                .OrderBy(d => d.BBox.Y + d.BBox.Height / 2f)
//                .ToList();

//            var rows = new List<List<Detection>>();
//            var currentRow = new List<Detection> { sorted[0] };

//            for (int i = 1; i < sorted.Count; i++)
//            {
//                float prevY = sorted[i - 1].BBox.Y + sorted[i - 1].BBox.Height / 2f;
//                float currY = sorted[i].BBox.Y + sorted[i].BBox.Height / 2f;
//                float avgH = (sorted[i - 1].BBox.Height + sorted[i].BBox.Height) / 2f;
//                float thr = avgH * rowTolerance + 30f;

//                if (Math.Abs(currY - prevY) <= thr)
//                    currentRow.Add(sorted[i]);
//                else
//                {
//                    rows.Add(currentRow);
//                    currentRow = new List<Detection> { sorted[i] };
//                }
//            }
//            rows.Add(currentRow);
//            return rows;
//        }

//        // ==================== PREPROCESSING ====================

//        private DenseTensor<float> PreprocessImage(Mat frame)
//        {
//            using var resized = new Mat();
//            Cv2.Resize(frame, resized, new OpenCvSharp.Size(_inputWidth, _inputHeight));
//            var tensor = new DenseTensor<float>(new[] { 1, 3, _inputHeight, _inputWidth });

//            for (int y = 0; y < _inputHeight; y++)
//                for (int x = 0; x < _inputWidth; x++)
//                {
//                    var p = resized.At<Vec3b>(y, x);
//                    tensor[0, 0, y, x] = p.Item2 / 255f;
//                    tensor[0, 1, y, x] = p.Item1 / 255f;
//                    tensor[0, 2, y, x] = p.Item0 / 255f;
//                }
//            return tensor;
//        }

//        private List<Detection> ParseOutput(float[] output, int imgW, int imgH, float conf)
//        {
//            var dets = new List<Detection>();
//            int nd = 8400, nc = 80;

//            for (int i = 0; i < nd; i++)
//            {
//                float x = output[i], y = output[i + nd],
//                      w = output[i + nd * 2], h = output[i + nd * 3];

//                float maxScore = 0; int cls = 0;
//                for (int c = 0; c < nc; c++)
//                {
//                    float s = output[i + nd * (4 + c)];
//                    if (s > maxScore) { maxScore = s; cls = c; }
//                }
//                if (maxScore < conf) continue;

//                float x1 = Math.Max(0, (x - w / 2) * imgW / _inputWidth);
//                float y1 = Math.Max(0, (y - h / 2) * imgH / _inputHeight);
//                float x2 = Math.Min(imgW, (x + w / 2) * imgW / _inputWidth);
//                float y2 = Math.Min(imgH, (y + h / 2) * imgH / _inputHeight);

//                if (x2 <= x1 || y2 <= y1) continue;

//                dets.Add(new Detection
//                {
//                    ClassId = cls,
//                    Confidence = maxScore,
//                    BBox = new Rect((int)x1, (int)y1, (int)(x2 - x1), (int)(y2 - y1))
//                });
//            }
//            return ApplyNMS(dets);
//        }

//        private List<Detection> ApplyNMS(List<Detection> dets, float iouThr = 0.45f)
//        {
//            var result = new List<Detection>();
//            var sorted = dets.OrderByDescending(d => d.Confidence).ToList();
//            while (sorted.Count > 0)
//            {
//                var best = sorted[0]; result.Add(best); sorted.RemoveAt(0);
//                sorted = sorted.Where(d => d.ClassId != best.ClassId
//                    || IoU(best.BBox, d.BBox) < iouThr).ToList();
//            }
//            return result;
//        }

//        private float IoU(Rect a, Rect b)
//        {
//            var ins = a.Intersect(b);
//            if (ins.Width <= 0 || ins.Height <= 0) return 0;
//            float ia = ins.Width * ins.Height;
//            float ua = a.Width * a.Height + b.Width * b.Height - ia;
//            return ua > 0 ? ia / ua : 0;
//        }

//        public void Dispose() => _inferenceSession?.Dispose();

//        // ==================== DETECTION CLASS ====================

//        public class Detection
//        {
//            public int ClassId { get; set; }
//            public float Confidence { get; set; }
//            public Rect BBox { get; set; }

//            public int TrackId { get; set; }
//            public bool IsInactive { get; set; } = false;
//            public float InactiveSeconds { get; set; } = 0f;

//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;

//            public int RowIndex { get; set; } = -1;

//            public string GetPersonState()
//            {
//                if (ClassId != 0) return "";
//                float r = (float)BBox.Height / Math.Max(BBox.Width, 1);
//                if (r < 1.2f) return "O'tirgan";
//                if (r > 2.2f) return "Tik";
//                return "Yurib";
//            }
//        }
//    }
//}














//using Microsoft.ML.OnnxRuntime;
//using Microsoft.ML.OnnxRuntime.Tensors;
//using OpenCvSharp;
//using System;
//using System.Collections.Generic;
//using System.Linq;

//namespace CameraApplication
//{
//    public class YOLODetector : IDisposable
//    {
//        private InferenceSession _inferenceSession;
//        private readonly int _inputWidth = 640;
//        private readonly int _inputHeight = 640;

//        // ==================== TRACKING ====================

//        private class TrackedPerson
//        {
//            public int Id { get; set; }
//            public Rect LastBBox { get; set; }
//            public string LastState { get; set; } = "";
//            public DateTime FirstSeenTime { get; set; } = DateTime.Now;

//            // Harakatsizlik
//            public DateTime LastActiveTime { get; set; } = DateTime.Now;
//            public bool IsInactive { get; set; } = false;

//            // Bosh yo'nalish tracking
//            public DateTime LookingAwayStart { get; set; } = DateTime.Now;
//            public bool IsCurrentlyAway { get; set; } = false;
//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;

//            // Frame counter — tez o'zgarishlarni filtrlash
//            public int FrontalFrameCount { get; set; } = 0;
//            public int AwayFrameCount { get; set; } = 0;

//            public PointF LastCenter => new PointF(
//                LastBBox.X + LastBBox.Width / 2f,
//                LastBBox.Y + LastBBox.Height / 2f
//            );
//        }

//        private List<TrackedPerson> _trackedPersons = new();
//        private int _nextPersonId = 1;

//        // ✅ QIZILGA TUSHGANDAN AYNAN 10 SEKUND O'TGACH RESET
//        private DateTime? _redAlertStart = null;
//        private const float RED_ALERT_RESET_DELAY = 10f;

//        private const float INACTIVE_TIMEOUT_SECONDS = 30f;
//        private const float LOOKING_AWAY_TIMEOUT_SECONDS = 30f;
//        private const float MATCH_DISTANCE_THRESHOLD = 80f;
//        private const float MOVEMENT_THRESHOLD = 15f;

//        private const int REQUIRED_AWAY_FRAMES = 5;
//        private const int REQUIRED_FRONTAL_FRAMES = 2;

//        public YOLODetector(string modelPath)
//        {
//            var opts = new SessionOptions
//            {
//                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
//            };
//            _inferenceSession = new InferenceSession(modelPath, opts);
//        }

//        // ==================== DETECT ====================

//        public List<Detection> Detect(Mat frame, float confThreshold = 0.4f,
//            List<FaceDetector.FaceResult> faces = null,
//            FaceDetector faceDetector = null)
//        {
//            var inputTensor = PreprocessImage(frame);
//            var inputs = new List<NamedOnnxValue>
//            {
//                NamedOnnxValue.CreateFromTensor("images", inputTensor)
//            };

//            using var results = _inferenceSession.Run(inputs);
//            var output = results.First().AsEnumerable<float>().ToArray();
//            var detections = ParseOutput(output, frame.Width, frame.Height, confThreshold);

//            UpdateTracking(detections, faces, faceDetector);

//            return detections;
//        }

//        // ==================== TRACKING LOGIC ====================

//        private void UpdateTracking(List<Detection> detections, List<FaceDetector.FaceResult> faces, FaceDetector faceDetector)
//        {
//            // ✅ QIZILGA TUSHGANDAN AYNAN 10 SEKUND O'TGACH TRACKING RESET
//            bool anyRedAlert = _trackedPersons.Any(tp => tp.IsLookingAway || tp.IsInactive);

//            if (anyRedAlert)
//            {
//                if (_redAlertStart == null)
//                {
//                    _redAlertStart = DateTime.Now;
//                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Qizil alert boshlandi.");
//                }

//                if ((DateTime.Now - _redAlertStart.Value).TotalSeconds >= RED_ALERT_RESET_DELAY)
//                {
//                    _trackedPersons.Clear();
//                    _nextPersonId = 1;
//                    _redAlertStart = null;
//                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Tracking reset qilindi.");
//                }
//            }
//            else
//            {
//                _redAlertStart = null;
//            }

//            var personDets = detections.Where(d => d.ClassId == 0).ToList();
//            var matchedIds = new HashSet<int>();

//            foreach (var det in personDets)
//            {
//                var center = new PointF(
//                    det.BBox.X + det.BBox.Width / 2f,
//                    det.BBox.Y + det.BBox.Height / 2f
//                );

//                TrackedPerson best = null;
//                float bestDist = MATCH_DISTANCE_THRESHOLD;

//                foreach (var tp in _trackedPersons)
//                {
//                    if (matchedIds.Contains(tp.Id)) continue;
//                    float d = Dist(center, tp.LastCenter);
//                    if (d < bestDist) { bestDist = d; best = tp; }
//                }

//                if (best != null)
//                {
//                    // ============================================
//                    // A. HARAKAT / INACTIVE HISOBI
//                    // ============================================
//                    float movement = Dist(center, best.LastCenter);
//                    string newState = GetPersonState(det.BBox);
//                    bool moving = movement > MOVEMENT_THRESHOLD;
//                    bool stChanged = newState != best.LastState && (newState == "Tik" || newState == "Yurib");

//                    if (moving || stChanged)
//                    {
//                        best.LastActiveTime = DateTime.Now;
//                        best.IsInactive = false;
//                    }
//                    else
//                    {
//                        double sec = (DateTime.Now - best.LastActiveTime).TotalSeconds;

//                        // ✅ ASOSIY O'ZGARISH:
//                        // Odam to'g'ri qarayotgan bo'lsa — qimirlamasa ham INACTIVE EMAS
//                        // Faqat yon/orqa qarayotgan odam harakatsiz bo'lsa INACTIVE hisoblanadi
//                        bool isLookingAway = best.IsCurrentlyAway || best.IsLookingAway;
//                        best.IsInactive = sec >= INACTIVE_TIMEOUT_SECONDS && isLookingAway;
//                    }

//                    // ============================================
//                    // B. BOSH YO'NALISHI (LOOKING AWAY)
//                    // ============================================
//                    int headDir = CheckHeadDirection(faces, faceDetector, det.BBox);

//                    if (headDir == 1) // ✅ TO'G'RI QARAYAPTI
//                    {
//                        best.FrontalFrameCount++;
//                        best.AwayFrameCount = 0;

//                        if (best.FrontalFrameCount >= REQUIRED_FRONTAL_FRAMES)
//                        {
//                            best.IsCurrentlyAway = false;
//                            best.IsLookingAway = false;
//                            best.LookingAwaySeconds = 0f;
//                            best.LookingAwayStart = DateTime.Now;
//                            // To'g'ri qarayotgan bo'lsa INACTIVE ham yo'q
//                            best.IsInactive = false;
//                        }
//                    }
//                    else if (headDir == -1) // ❌ YONGA / ORQAGA QARAYAPTI
//                    {
//                        best.AwayFrameCount++;
//                        best.FrontalFrameCount = 0;

//                        if (best.AwayFrameCount >= REQUIRED_AWAY_FRAMES)
//                        {
//                            if (!best.IsCurrentlyAway)
//                            {
//                                best.LookingAwayStart = DateTime.Now;
//                                best.IsCurrentlyAway = true;
//                            }

//                            double awaySec = (DateTime.Now - best.LookingAwayStart).TotalSeconds;
//                            best.LookingAwaySeconds = (float)awaySec;
//                            best.IsLookingAway = awaySec >= LOOKING_AWAY_TIMEOUT_SECONDS;
//                        }
//                    }
//                    // headDir == 0 — avvalgi holat saqlanadi

//                    // Frame counterlarni cheklash
//                    best.FrontalFrameCount = Math.Min(best.FrontalFrameCount, REQUIRED_FRONTAL_FRAMES + 5);
//                    best.AwayFrameCount = Math.Min(best.AwayFrameCount, REQUIRED_AWAY_FRAMES + 5);

//                    // ============================================
//                    // C. TRACK YANGILASH
//                    // ============================================
//                    best.LastBBox = det.BBox;
//                    best.LastState = newState;
//                    matchedIds.Add(best.Id);

//                    det.TrackId = best.Id;
//                    det.IsInactive = best.IsInactive;
//                    det.InactiveSeconds = (float)(DateTime.Now - best.LastActiveTime).TotalSeconds;
//                    det.IsLookingAway = best.IsLookingAway;
//                    det.LookingAwaySeconds = best.LookingAwaySeconds;
//                }
//                else
//                {
//                    // YANGI ODAM QO'SHISH
//                    var np = new TrackedPerson
//                    {
//                        Id = _nextPersonId++,
//                        LastBBox = det.BBox,
//                        LastState = GetPersonState(det.BBox),
//                        LastActiveTime = DateTime.Now,
//                        LookingAwayStart = DateTime.Now,
//                        IsCurrentlyAway = false,
//                        IsLookingAway = false,
//                        LookingAwaySeconds = 0f,
//                        FrontalFrameCount = 0,
//                        AwayFrameCount = 0,
//                        FirstSeenTime = DateTime.Now
//                    };
//                    _trackedPersons.Add(np);
//                    matchedIds.Add(np.Id);

//                    det.TrackId = np.Id;
//                    det.IsInactive = false;
//                    det.IsLookingAway = false;
//                    det.LookingAwaySeconds = 0f;
//                }
//            }

//            // KADRDAN CHIQIB KETGANLARNI TOZALASH
//            _trackedPersons.RemoveAll(tp => !matchedIds.Contains(tp.Id) &&
//                                           (DateTime.Now - tp.LastActiveTime).TotalSeconds > 5);
//        }

//        private static int CheckHeadDirection(
//            List<FaceDetector.FaceResult> faces,
//            FaceDetector faceDetector,
//            Rect personBbox)
//        {
//            if (faces == null || faceDetector == null) return 1;

//            var face = faceDetector.FindFaceInPersonRegion(faces, personBbox);

//            if (face == null)
//                return -1;

//            if (face.IsFrontal)
//                return 1;
//            else
//                return 0;
//        }

//        private static float Dist(PointF a, PointF b)
//        {
//            float dx = a.X - b.X, dy = a.Y - b.Y;
//            return (float)Math.Sqrt(dx * dx + dy * dy);
//        }

//        private static string GetPersonState(Rect bbox)
//        {
//            float ratio = (float)bbox.Height / Math.Max(bbox.Width, 1);
//            if (ratio < 1.2f) return "O'tirgan";
//            if (ratio > 2.2f) return "Tik";
//            return "Yurib";
//        }

//        // ==================== ROW DETECTION ====================

//        public static List<List<Detection>> GroupIntoRows(
//            List<Detection> personDetections, float rowTolerance = 0.15f)
//        {
//            if (!personDetections.Any()) return new();

//            var sorted = personDetections
//                .OrderBy(d => d.BBox.Y + d.BBox.Height / 2f)
//                .ToList();

//            var rows = new List<List<Detection>>();
//            var currentRow = new List<Detection> { sorted[0] };

//            for (int i = 1; i < sorted.Count; i++)
//            {
//                float prevY = sorted[i - 1].BBox.Y + sorted[i - 1].BBox.Height / 2f;
//                float currY = sorted[i].BBox.Y + sorted[i].BBox.Height / 2f;
//                float avgH = (sorted[i - 1].BBox.Height + sorted[i].BBox.Height) / 2f;
//                float thr = avgH * rowTolerance + 30f;

//                if (Math.Abs(currY - prevY) <= thr)
//                    currentRow.Add(sorted[i]);
//                else
//                {
//                    rows.Add(currentRow);
//                    currentRow = new List<Detection> { sorted[i] };
//                }
//            }
//            rows.Add(currentRow);
//            return rows;
//        }

//        // ==================== PREPROCESSING ====================

//        private DenseTensor<float> PreprocessImage(Mat frame)
//        {
//            using var resized = new Mat();
//            Cv2.Resize(frame, resized, new OpenCvSharp.Size(_inputWidth, _inputHeight));
//            var tensor = new DenseTensor<float>(new[] { 1, 3, _inputHeight, _inputWidth });

//            for (int y = 0; y < _inputHeight; y++)
//                for (int x = 0; x < _inputWidth; x++)
//                {
//                    var p = resized.At<Vec3b>(y, x);
//                    tensor[0, 0, y, x] = p.Item2 / 255f;
//                    tensor[0, 1, y, x] = p.Item1 / 255f;
//                    tensor[0, 2, y, x] = p.Item0 / 255f;
//                }
//            return tensor;
//        }

//        private List<Detection> ParseOutput(float[] output, int imgW, int imgH, float conf)
//        {
//            var dets = new List<Detection>();
//            int nd = 8400, nc = 80;

//            for (int i = 0; i < nd; i++)
//            {
//                float x = output[i], y = output[i + nd],
//                      w = output[i + nd * 2], h = output[i + nd * 3];

//                float maxScore = 0; int cls = 0;
//                for (int c = 0; c < nc; c++)
//                {
//                    float s = output[i + nd * (4 + c)];
//                    if (s > maxScore) { maxScore = s; cls = c; }
//                }
//                if (maxScore < conf) continue;

//                float x1 = Math.Max(0, (x - w / 2) * imgW / _inputWidth);
//                float y1 = Math.Max(0, (y - h / 2) * imgH / _inputHeight);
//                float x2 = Math.Min(imgW, (x + w / 2) * imgW / _inputWidth);
//                float y2 = Math.Min(imgH, (y + h / 2) * imgH / _inputHeight);

//                if (x2 <= x1 || y2 <= y1) continue;

//                dets.Add(new Detection
//                {
//                    ClassId = cls,
//                    Confidence = maxScore,
//                    BBox = new Rect((int)x1, (int)y1, (int)(x2 - x1), (int)(y2 - y1))
//                });
//            }
//            return ApplyNMS(dets);
//        }

//        private List<Detection> ApplyNMS(List<Detection> dets, float iouThr = 0.45f)
//        {
//            var result = new List<Detection>();
//            var sorted = dets.OrderByDescending(d => d.Confidence).ToList();
//            while (sorted.Count > 0)
//            {
//                var best = sorted[0]; result.Add(best); sorted.RemoveAt(0);
//                sorted = sorted.Where(d => d.ClassId != best.ClassId
//                    || IoU(best.BBox, d.BBox) < iouThr).ToList();
//            }
//            return result;
//        }

//        private float IoU(Rect a, Rect b)
//        {
//            var ins = a.Intersect(b);
//            if (ins.Width <= 0 || ins.Height <= 0) return 0;
//            float ia = ins.Width * ins.Height;
//            float ua = a.Width * a.Height + b.Width * b.Height - ia;
//            return ua > 0 ? ia / ua : 0;
//        }

//        public void Dispose() => _inferenceSession?.Dispose();

//        // ==================== DETECTION CLASS ====================

//        public class Detection
//        {
//            public int ClassId { get; set; }
//            public float Confidence { get; set; }
//            public Rect BBox { get; set; }

//            public int TrackId { get; set; }
//            public bool IsInactive { get; set; } = false;
//            public float InactiveSeconds { get; set; } = 0f;

//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;

//            public int RowIndex { get; set; } = -1;

//            public string GetPersonState()
//            {
//                if (ClassId != 0) return "";
//                float r = (float)BBox.Height / Math.Max(BBox.Width, 1);
//                if (r < 1.2f) return "O'tirgan";
//                if (r > 2.2f) return "Tik";
//                return "Yurib";
//            }
//        }
//    }
//}








//using Microsoft.ML.OnnxRuntime;
//using Microsoft.ML.OnnxRuntime.Tensors;
//using OpenCvSharp;
//using System;
//using System.Collections.Generic;
//using System.Linq;

//namespace CameraApplication
//{
//    public class YOLODetector : IDisposable
//    {
//        private InferenceSession _inferenceSession;
//        private readonly int _inputWidth = 640;
//        private readonly int _inputHeight = 640;

//        // ==================== TRACKING ====================

//        private class TrackedPerson
//        {
//            public int Id { get; set; }
//            public Rect LastBBox { get; set; }
//            public string LastState { get; set; } = "";
//            public DateTime FirstSeenTime { get; set; } = DateTime.Now;

//            // Harakatsizlik
//            public DateTime LastActiveTime { get; set; } = DateTime.Now;
//            public bool IsInactive { get; set; } = false;

//            // Bosh yo'nalish tracking
//            public DateTime LookingAwayStart { get; set; } = DateTime.Now;
//            public bool IsCurrentlyAway { get; set; } = false;
//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;

//            // Frame counter — tez o'zgarishlarni filtrlash
//            public int FrontalFrameCount { get; set; } = 0;
//            public int AwayFrameCount { get; set; } = 0;

//            // ✅ YANGI: Yuz yo'qolgan vaqtni belgilash uchun
//            // Faqat shu vaqtdan beri UZLUKSIZ yo'qolsa yon deb hisoblaymiz
//            public DateTime AwayFrameStart { get; set; } = DateTime.Now;

//            public PointF LastCenter => new PointF(
//                LastBBox.X + LastBBox.Width / 2f,
//                LastBBox.Y + LastBBox.Height / 2f
//            );
//        }

//        private List<TrackedPerson> _trackedPersons = new();
//        private int _nextPersonId = 1;

//        // ✅ QIZILGA TUSHGANDAN AYNAN 10 SEKUND O'TGACH RESET
//        private DateTime? _redAlertStart = null;
//        private const float RED_ALERT_RESET_DELAY = 3f;

//        private const float INACTIVE_TIMEOUT_SECONDS = 30f;
//        private const float LOOKING_AWAY_TIMEOUT_SECONDS = 30f;
//        private const float MATCH_DISTANCE_THRESHOLD = 80f;
//        private const float MOVEMENT_THRESHOLD = 15f;

//        private const int REQUIRED_AWAY_FRAMES = 5;
//        private const int REQUIRED_FRONTAL_FRAMES = 2;

//        // ✅ YANGI: Yuz kamida shu qancha sekund UZLUKSIZ yo'qolsa — yon deb hisoblaymiz
//        // Bu false-positive larni kamaytiradi (yoritish, soya, kamera titroq va h.k.)
//        private const float AWAY_CONFIRM_SECONDS = 3f;

//        public YOLODetector(string modelPath)
//        {
//            var opts = new SessionOptions
//            {
//                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
//            };
//            _inferenceSession = new InferenceSession(modelPath, opts);
//        }

//        // ==================== DETECT ====================

//        public List<Detection> Detect(Mat frame, float confThreshold = 0.4f,
//            List<FaceDetector.FaceResult> faces = null,
//            FaceDetector faceDetector = null)
//        {
//            var inputTensor = PreprocessImage(frame);
//            var inputs = new List<NamedOnnxValue>
//            {
//                NamedOnnxValue.CreateFromTensor("images", inputTensor)
//            };

//            using var results = _inferenceSession.Run(inputs);
//            var output = results.First().AsEnumerable<float>().ToArray();
//            var detections = ParseOutput(output, frame.Width, frame.Height, confThreshold);

//            UpdateTracking(detections, faces, faceDetector);

//            return detections;
//        }

//        // ==================== TRACKING LOGIC ====================

//        private void UpdateTracking(List<Detection> detections, List<FaceDetector.FaceResult> faces, FaceDetector faceDetector)
//        {
//            // ✅ QIZILGA TUSHGANDAN AYNAN 10 SEKUND O'TGACH TRACKING RESET
//            bool anyRedAlert = _trackedPersons.Any(tp => tp.IsLookingAway || tp.IsInactive);

//            if (anyRedAlert)
//            {
//                if (_redAlertStart == null)
//                {
//                    _redAlertStart = DateTime.Now;
//                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Qizil alert boshlandi.");
//                }

//                if ((DateTime.Now - _redAlertStart.Value).TotalSeconds >= RED_ALERT_RESET_DELAY)
//                {
//                    _trackedPersons.Clear();
//                    _nextPersonId = 1;
//                    _redAlertStart = null;
//                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Tracking reset qilindi.");
//                }
//            }
//            else
//            {
//                _redAlertStart = null;
//            }

//            var personDets = detections.Where(d => d.ClassId == 0).ToList();
//            var matchedIds = new HashSet<int>();

//            foreach (var det in personDets)
//            {
//                var center = new PointF(
//                    det.BBox.X + det.BBox.Width / 2f,
//                    det.BBox.Y + det.BBox.Height / 2f
//                );

//                TrackedPerson best = null;
//                float bestDist = MATCH_DISTANCE_THRESHOLD;

//                foreach (var tp in _trackedPersons)
//                {
//                    if (matchedIds.Contains(tp.Id)) continue;
//                    float d = Dist(center, tp.LastCenter);
//                    if (d < bestDist) { bestDist = d; best = tp; }
//                }

//                if (best != null)
//                {
//                    // ============================================
//                    // A. HARAKAT / INACTIVE HISOBI
//                    // ============================================
//                    float movement = Dist(center, best.LastCenter);
//                    string newState = GetPersonState(det.BBox);
//                    bool moving = movement > MOVEMENT_THRESHOLD;
//                    bool stChanged = newState != best.LastState && (newState == "Tik" || newState == "Yurib");

//                    if (moving || stChanged)
//                    {
//                        best.LastActiveTime = DateTime.Now;
//                        best.IsInactive = false;
//                    }
//                    else
//                    {
//                        double sec = (DateTime.Now - best.LastActiveTime).TotalSeconds;

//                        // ✅ Faqat yon/orqa qarayotgan odam harakatsiz bo'lsa INACTIVE
//                        // To'g'ri qarayotgan odam qimirlamasa ham QIZIL EMAS
//                        bool isLookingAway = best.IsCurrentlyAway || best.IsLookingAway;
//                        best.IsInactive = sec >= INACTIVE_TIMEOUT_SECONDS && isLookingAway;
//                    }

//                    // ============================================
//                    // B. BOSH YO'NALISHI (LOOKING AWAY)
//                    // ============================================
//                    int headDir = CheckHeadDirection(faces, faceDetector, det.BBox);

//                    if (headDir == 1) // ✅ TO'G'RI QARAYAPTI
//                    {
//                        best.FrontalFrameCount++;
//                        best.AwayFrameCount = 0;
//                        best.AwayFrameStart = DateTime.Now; // ← away timer reset

//                        if (best.FrontalFrameCount >= REQUIRED_FRONTAL_FRAMES)
//                        {
//                            best.IsCurrentlyAway = false;
//                            best.IsLookingAway = false;
//                            best.LookingAwaySeconds = 0f;
//                            best.LookingAwayStart = DateTime.Now;
//                            best.IsInactive = false; // ← to'g'ri qarayotganda inactive ham yo'q
//                        }
//                    }
//                    else if (headDir == -1) // ❌ YONGA / ORQAGA QARAYAPTI
//                    {
//                        // Birinchi marta yo'qolgan vaqtni belgilash
//                        if (best.AwayFrameCount == 0)
//                            best.AwayFrameStart = DateTime.Now;

//                        best.AwayFrameCount++;
//                        best.FrontalFrameCount = 0;

//                        // ✅ ASOSIY HIMOYA:
//                        // Faqat REQUIRED_AWAY_FRAMES ham, AWAY_CONFIRM_SECONDS ham
//                        // to'lganda yon deb hisoblaymiz.
//                        // Bu yoritish/soya/kamera titroq kabi 1-2 framelik
//                        // yo'qolishlarni e'tiborsiz qoldiradi.
//                        double awayConfirmSec = (DateTime.Now - best.AwayFrameStart).TotalSeconds;
//                        bool awayConfirmed = best.AwayFrameCount >= REQUIRED_AWAY_FRAMES
//                                          && awayConfirmSec >= AWAY_CONFIRM_SECONDS;

//                        if (awayConfirmed)
//                        {
//                            if (!best.IsCurrentlyAway)
//                            {
//                                best.LookingAwayStart = DateTime.Now;
//                                best.IsCurrentlyAway = true;
//                            }

//                            double totalAwaySec = (DateTime.Now - best.LookingAwayStart).TotalSeconds;
//                            best.LookingAwaySeconds = (float)totalAwaySec;
//                            best.IsLookingAway = totalAwaySec >= LOOKING_AWAY_TIMEOUT_SECONDS;
//                        }
//                    }
//                    // headDir == 0 — avvalgi holat saqlanadi (qisman yon, transition)

//                    // Frame counterlarni cheklash
//                    best.FrontalFrameCount = Math.Min(best.FrontalFrameCount, REQUIRED_FRONTAL_FRAMES + 5);
//                    best.AwayFrameCount = Math.Min(best.AwayFrameCount, REQUIRED_AWAY_FRAMES + 5);

//                    // ============================================
//                    // C. TRACK YANGILASH
//                    // ============================================
//                    best.LastBBox = det.BBox;
//                    best.LastState = newState;
//                    matchedIds.Add(best.Id);

//                    det.TrackId = best.Id;
//                    det.IsInactive = best.IsInactive;
//                    det.InactiveSeconds = (float)(DateTime.Now - best.LastActiveTime).TotalSeconds;
//                    det.IsLookingAway = best.IsLookingAway;
//                    det.LookingAwaySeconds = best.LookingAwaySeconds;
//                }
//                else
//                {
//                    // YANGI ODAM QO'SHISH
//                    var np = new TrackedPerson
//                    {
//                        Id = _nextPersonId++,
//                        LastBBox = det.BBox,
//                        LastState = GetPersonState(det.BBox),
//                        LastActiveTime = DateTime.Now,
//                        LookingAwayStart = DateTime.Now,
//                        AwayFrameStart = DateTime.Now,
//                        IsCurrentlyAway = false,
//                        IsLookingAway = false,
//                        LookingAwaySeconds = 0f,
//                        FrontalFrameCount = 0,
//                        AwayFrameCount = 0,
//                        FirstSeenTime = DateTime.Now
//                    };
//                    _trackedPersons.Add(np);
//                    matchedIds.Add(np.Id);

//                    det.TrackId = np.Id;
//                    det.IsInactive = false;
//                    det.IsLookingAway = false;
//                    det.LookingAwaySeconds = 0f;
//                }
//            }

//            // KADRDAN CHIQIB KETGANLARNI TOZALASH
//            _trackedPersons.RemoveAll(tp => !matchedIds.Contains(tp.Id) &&
//                                           (DateTime.Now - tp.LastActiveTime).TotalSeconds > 5);
//        }

//        private static int CheckHeadDirection(
//            List<FaceDetector.FaceResult> faces,
//            FaceDetector faceDetector,
//            Rect personBbox)
//        {
//            if (faces == null || faceDetector == null) return 1;

//            var face = faceDetector.FindFaceInPersonRegion(faces, personBbox);

//            if (face == null)
//                return -1;

//            if (face.IsFrontal)
//                return 1;
//            else
//                return 0;
//        }

//        private static float Dist(PointF a, PointF b)
//        {
//            float dx = a.X - b.X, dy = a.Y - b.Y;
//            return (float)Math.Sqrt(dx * dx + dy * dy);
//        }

//        private static string GetPersonState(Rect bbox)
//        {
//            float ratio = (float)bbox.Height / Math.Max(bbox.Width, 1);
//            if (ratio < 1.2f) return "O'tirgan";
//            if (ratio > 2.2f) return "Tik";
//            return "Yurib";
//        }

//        // ==================== ROW DETECTION ====================

//        public static List<List<Detection>> GroupIntoRows(
//            List<Detection> personDetections, float rowTolerance = 0.15f)
//        {
//            if (!personDetections.Any()) return new();

//            var sorted = personDetections
//                .OrderBy(d => d.BBox.Y + d.BBox.Height / 2f)
//                .ToList();

//            var rows = new List<List<Detection>>();
//            var currentRow = new List<Detection> { sorted[0] };

//            for (int i = 1; i < sorted.Count; i++)
//            {
//                float prevY = sorted[i - 1].BBox.Y + sorted[i - 1].BBox.Height / 2f;
//                float currY = sorted[i].BBox.Y + sorted[i].BBox.Height / 2f;
//                float avgH = (sorted[i - 1].BBox.Height + sorted[i].BBox.Height) / 2f;
//                float thr = avgH * rowTolerance + 30f;

//                if (Math.Abs(currY - prevY) <= thr)
//                    currentRow.Add(sorted[i]);
//                else
//                {
//                    rows.Add(currentRow);
//                    currentRow = new List<Detection> { sorted[i] };
//                }
//            }
//            rows.Add(currentRow);
//            return rows;
//        }

//        // ==================== PREPROCESSING ====================

//        private DenseTensor<float> PreprocessImage(Mat frame)
//        {
//            using var resized = new Mat();
//            Cv2.Resize(frame, resized, new OpenCvSharp.Size(_inputWidth, _inputHeight));
//            var tensor = new DenseTensor<float>(new[] { 1, 3, _inputHeight, _inputWidth });

//            for (int y = 0; y < _inputHeight; y++)
//                for (int x = 0; x < _inputWidth; x++)
//                {
//                    var p = resized.At<Vec3b>(y, x);
//                    tensor[0, 0, y, x] = p.Item2 / 255f;
//                    tensor[0, 1, y, x] = p.Item1 / 255f;
//                    tensor[0, 2, y, x] = p.Item0 / 255f;
//                }
//            return tensor;
//        }

//        private List<Detection> ParseOutput(float[] output, int imgW, int imgH, float conf)
//        {
//            var dets = new List<Detection>();
//            int nd = 8400, nc = 80;

//            for (int i = 0; i < nd; i++)
//            {
//                float x = output[i], y = output[i + nd],
//                      w = output[i + nd * 2], h = output[i + nd * 3];

//                float maxScore = 0; int cls = 0;
//                for (int c = 0; c < nc; c++)
//                {
//                    float s = output[i + nd * (4 + c)];
//                    if (s > maxScore) { maxScore = s; cls = c; }
//                }
//                if (maxScore < conf) continue;

//                float x1 = Math.Max(0, (x - w / 2) * imgW / _inputWidth);
//                float y1 = Math.Max(0, (y - h / 2) * imgH / _inputHeight);
//                float x2 = Math.Min(imgW, (x + w / 2) * imgW / _inputWidth);
//                float y2 = Math.Min(imgH, (y + h / 2) * imgH / _inputHeight);

//                if (x2 <= x1 || y2 <= y1) continue;

//                dets.Add(new Detection
//                {
//                    ClassId = cls,
//                    Confidence = maxScore,
//                    BBox = new Rect((int)x1, (int)y1, (int)(x2 - x1), (int)(y2 - y1))
//                });
//            }
//            return ApplyNMS(dets);
//        }

//        private List<Detection> ApplyNMS(List<Detection> dets, float iouThr = 0.45f)
//        {
//            var result = new List<Detection>();
//            var sorted = dets.OrderByDescending(d => d.Confidence).ToList();
//            while (sorted.Count > 0)
//            {
//                var best = sorted[0]; result.Add(best); sorted.RemoveAt(0);
//                sorted = sorted.Where(d => d.ClassId != best.ClassId
//                    || IoU(best.BBox, d.BBox) < iouThr).ToList();
//            }
//            return result;
//        }

//        private float IoU(Rect a, Rect b)
//        {
//            var ins = a.Intersect(b);
//            if (ins.Width <= 0 || ins.Height <= 0) return 0;
//            float ia = ins.Width * ins.Height;
//            float ua = a.Width * a.Height + b.Width * b.Height - ia;
//            return ua > 0 ? ia / ua : 0;
//        }

//        public void Dispose() => _inferenceSession?.Dispose();

//        // ==================== DETECTION CLASS ====================

//        public class Detection
//        {
//            public int ClassId { get; set; }
//            public float Confidence { get; set; }
//            public Rect BBox { get; set; }

//            public int TrackId { get; set; }
//            public bool IsInactive { get; set; } = false;
//            public float InactiveSeconds { get; set; } = 0f;

//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;

//            public int RowIndex { get; set; } = -1;

//            public string GetPersonState()
//            {
//                if (ClassId != 0) return "";
//                float r = (float)BBox.Height / Math.Max(BBox.Width, 1);
//                if (r < 1.2f) return "O'tirgan";
//                if (r > 2.2f) return "Tik";
//                return "Yurib";
//            }
//        }


//    }
//}









//using Microsoft.ML.OnnxRuntime;
//using Microsoft.ML.OnnxRuntime.Tensors;
//using OpenCvSharp;
//using System;
//using System.Collections.Generic;
//using System.Linq;

//namespace CameraApplication
//{
//    public class YOLODetector : IDisposable
//    {
//        private InferenceSession _inferenceSession;
//        private readonly int _inputWidth = 640;
//        private readonly int _inputHeight = 640;

//        // ==================== TRACKING ====================

//        private class TrackedPerson
//        {
//            public int Id { get; set; }
//            public Rect LastBBox { get; set; }
//            public string LastState { get; set; } = "";
//            public DateTime FirstSeenTime { get; set; } = DateTime.Now;

//            // Harakatsizlik
//            public DateTime LastActiveTime { get; set; } = DateTime.Now;
//            public bool IsInactive { get; set; } = false;

//            // Bosh yo'nalish tracking
//            public DateTime LookingAwayStart { get; set; } = DateTime.Now;
//            public bool IsCurrentlyAway { get; set; } = false;
//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;

//            // Frame counterlar
//            public int FrontalFrameCount { get; set; } = 0;
//            public int AwayFrameCount { get; set; } = 0;

//            // Yuz/bosh yo'qolgan vaqt (false-positive himoyasi)
//            public DateTime AwayFrameStart { get; set; } = DateTime.Now;

//            public PointF LastCenter => new PointF(
//                LastBBox.X + LastBBox.Width / 2f,
//                LastBBox.Y + LastBBox.Height / 2f
//            );
//        }

//        private List<TrackedPerson> _trackedPersons = new();
//        private int _nextPersonId = 1;

//        // Qizilga tushgandan 10 sekund o'tgach tracking reset
//        private DateTime? _redAlertStart = null;
//        private const float RED_ALERT_RESET_DELAY = 10f;

//        private const float INACTIVE_TIMEOUT_SECONDS = 30f;
//        private const float LOOKING_AWAY_TIMEOUT_SECONDS = 30f;
//        private const float MATCH_DISTANCE_THRESHOLD = 80f;
//        private const float MOVEMENT_THRESHOLD = 15f;

//        private const int REQUIRED_AWAY_FRAMES = 5;
//        private const int REQUIRED_FRONTAL_FRAMES = 2;

//        // Kamida 3 sekund UZLUKSIZ yo'qolsa yon deyamiz (false-positive himoya)
//        private const float AWAY_CONFIRM_SECONDS = 3f;

//        public YOLODetector(string modelPath)
//        {
//            var opts = new SessionOptions
//            {
//                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
//            };
//            _inferenceSession = new InferenceSession(modelPath, opts);
//        }

//        // ==================== DETECT ====================

//        /// <summary>
//        /// YOLO detection + tracking.
//        /// poses — PoseDetector dan kelgan skelet natijalar.
//        ///         Holat (O'tirgan/Tik/Yurib) va bosh yo'nalish shu orqali aniqlanadi.
//        /// </summary>
//        public List<Detection> Detect(Mat frame, float confThreshold = 0.4f,
//            List<PoseDetector.PoseResult> poses = null)
//        {
//            var inputTensor = PreprocessImage(frame);
//            var inputs = new List<NamedOnnxValue>
//            {
//                NamedOnnxValue.CreateFromTensor("images", inputTensor)
//            };

//            using var results = _inferenceSession.Run(inputs);
//            var output = results.First().AsEnumerable<float>().ToArray();
//            var detections = ParseOutput(output, frame.Width, frame.Height, confThreshold);

//            // Pose natijalarini detection bilan moslashtirish
//            if (poses != null && poses.Count > 0)
//                MatchPosesToDetections(detections, poses);

//            UpdateTracking(detections, poses);
//            return detections;
//        }

//        // ==================== POSE MATCHING ====================


//        private void MatchPosesToDetections(List<Detection> detections,
//            List<PoseDetector.PoseResult> poses)
//        {
//            foreach (var det in detections.Where(d => d.ClassId == 0))
//            {
//                PoseDetector.PoseResult best = null;
//                float bestIoU = 0.3f;

//                foreach (var pose in poses)
//                {
//                    float iou = IoU(det.BBox, pose.BBox);
//                    if (iou > bestIoU) { bestIoU = iou; best = pose; }
//                }

//                if (best != null)
//                {
//                    det.PersonState = best.GetState();
//                    det.PoseResult = best; // Tracking uchun saqlaymiz
//                }
//                else
//                {
//                    det.PersonState = FallbackState(det.BBox);
//                }
//            }
//        }

//        private static string FallbackState(Rect bbox)
//        {
//            float ratio = (float)bbox.Height / Math.Max(bbox.Width, 1);
//            if (ratio < 1.1f) return "O'tirgan";
//            if (ratio > 1.6f) return "Tik";
//            return "Yurib";
//        }

//        // ==================== TRACKING LOGIC ====================

//        private void UpdateTracking(List<Detection> detections,
//            List<PoseDetector.PoseResult> poses)
//        {
//            // Qizilga tushgandan 10 sekund o'tgach reset
//            bool anyRedAlert = _trackedPersons.Any(tp => tp.IsLookingAway || tp.IsInactive);
//            if (anyRedAlert)
//            {
//                if (_redAlertStart == null)
//                {
//                    _redAlertStart = DateTime.Now;
//                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Qizil alert boshlandi.");
//                }

//                if ((DateTime.Now - _redAlertStart.Value).TotalSeconds >= RED_ALERT_RESET_DELAY)
//                {
//                    _trackedPersons.Clear();
//                    _nextPersonId = 1;
//                    _redAlertStart = null;
//                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Tracking reset qilindi.");
//                }
//            }
//            else
//            {
//                _redAlertStart = null;
//            }

//            var personDets = detections.Where(d => d.ClassId == 0).ToList();
//            var matchedIds = new HashSet<int>();

//            foreach (var det in personDets)
//            {
//                var center = new PointF(
//                    det.BBox.X + det.BBox.Width / 2f,
//                    det.BBox.Y + det.BBox.Height / 2f
//                );

//                TrackedPerson best = null;
//                float bestDist = MATCH_DISTANCE_THRESHOLD;

//                foreach (var tp in _trackedPersons)
//                {
//                    if (matchedIds.Contains(tp.Id)) continue;
//                    float d = Dist(center, tp.LastCenter);
//                    if (d < bestDist) { bestDist = d; best = tp; }
//                }

//                if (best != null)
//                {
//                    // ============================================
//                    // A. HARAKAT / INACTIVE
//                    // ============================================
//                    float movement = Dist(center, best.LastCenter);
//                    string newState = det.PersonState;
//                    bool moving = movement > MOVEMENT_THRESHOLD;
//                    bool stChanged = newState != best.LastState &&
//                                      (newState == "Tik" || newState == "Yurib");

//                    if (moving || stChanged)
//                    {
//                        best.LastActiveTime = DateTime.Now;
//                        best.IsInactive = false;
//                    }
//                    else
//                    {
//                        double sec = (DateTime.Now - best.LastActiveTime).TotalSeconds;
//                        // Faqat yon/orqa qarayotgan odam INACTIVE bo'ladi
//                        bool isAway = best.IsCurrentlyAway || best.IsLookingAway;
//                        best.IsInactive = sec >= INACTIVE_TIMEOUT_SECONDS && isAway;
//                    }

//                    // ============================================
//                    // B. BOSH YO'NALISHI — POSE ORQALI
//                    //
//                    // det.PoseResult mavjud bo'lsa → pose nuqtalaridan aniqlash
//                    // yo'q bo'lsa → noma'lum (0) qaytaradi
//                    // ============================================
//                    int headDir = det.PoseResult != null
//                        ? det.PoseResult.GetHeadDirection()
//                        : 0; // Pose topilmasa — avvalgi holat saqlanadi

//                    if (headDir == 1) // ✅ TO'G'RI QARAYAPTI
//                    {
//                        best.FrontalFrameCount++;
//                        best.AwayFrameCount = 0;
//                        best.AwayFrameStart = DateTime.Now;

//                        if (best.FrontalFrameCount >= REQUIRED_FRONTAL_FRAMES)
//                        {
//                            best.IsCurrentlyAway = false;
//                            best.IsLookingAway = false;
//                            best.LookingAwaySeconds = 0f;
//                            best.LookingAwayStart = DateTime.Now;
//                            best.IsInactive = false;
//                        }
//                    }
//                    else if (headDir == -1) // ❌ YON / ORQA
//                    {
//                        if (best.AwayFrameCount == 0)
//                            best.AwayFrameStart = DateTime.Now;

//                        best.AwayFrameCount++;
//                        best.FrontalFrameCount = 0;

//                        // Kamida AWAY_CONFIRM_SECONDS va REQUIRED_AWAY_FRAMES
//                        // bo'lganda yon deb hisoblaymiz (false-positive himoya)
//                        double awayConfirmSec = (DateTime.Now - best.AwayFrameStart).TotalSeconds;
//                        bool awayConfirmed = best.AwayFrameCount >= REQUIRED_AWAY_FRAMES
//                                             && awayConfirmSec >= AWAY_CONFIRM_SECONDS;

//                        if (awayConfirmed)
//                        {
//                            if (!best.IsCurrentlyAway)
//                            {
//                                best.LookingAwayStart = DateTime.Now;
//                                best.IsCurrentlyAway = true;
//                            }

//                            double awaySec = (DateTime.Now - best.LookingAwayStart).TotalSeconds;
//                            best.LookingAwaySeconds = (float)awaySec;
//                            best.IsLookingAway = awaySec >= LOOKING_AWAY_TIMEOUT_SECONDS;
//                        }
//                    }
//                    // headDir == 0 → avvalgi holat saqlanadi

//                    best.FrontalFrameCount = Math.Min(best.FrontalFrameCount, REQUIRED_FRONTAL_FRAMES + 5);
//                    best.AwayFrameCount = Math.Min(best.AwayFrameCount, REQUIRED_AWAY_FRAMES + 5);

//                    // ============================================
//                    // C. TRACK YANGILASH
//                    // ============================================
//                    best.LastBBox = det.BBox;
//                    best.LastState = newState;
//                    matchedIds.Add(best.Id);

//                    det.TrackId = best.Id;
//                    det.IsInactive = best.IsInactive;
//                    det.InactiveSeconds = (float)(DateTime.Now - best.LastActiveTime).TotalSeconds;
//                    det.IsLookingAway = best.IsLookingAway;
//                    det.LookingAwaySeconds = best.LookingAwaySeconds;
//                }
//                else
//                {
//                    // YANGI ODAM
//                    var np = new TrackedPerson
//                    {
//                        Id = _nextPersonId++,
//                        LastBBox = det.BBox,
//                        LastState = det.PersonState,
//                        LastActiveTime = DateTime.Now,
//                        LookingAwayStart = DateTime.Now,
//                        AwayFrameStart = DateTime.Now,
//                        FirstSeenTime = DateTime.Now
//                    };
//                    _trackedPersons.Add(np);
//                    matchedIds.Add(np.Id);

//                    det.TrackId = np.Id;
//                    det.IsInactive = false;
//                    det.IsLookingAway = false;
//                    det.LookingAwaySeconds = 0f;
//                }
//            }

//            // Kadrdan chiqib ketganlarni tozalash
//            _trackedPersons.RemoveAll(tp =>
//                !matchedIds.Contains(tp.Id) &&
//                (DateTime.Now - tp.LastActiveTime).TotalSeconds > 5);
//        }

//        private static float Dist(PointF a, PointF b)
//        {
//            float dx = a.X - b.X, dy = a.Y - b.Y;
//            return (float)Math.Sqrt(dx * dx + dy * dy);
//        }

//        // ==================== ROW DETECTION ====================

//        public static List<List<Detection>> GroupIntoRows(
//            List<Detection> personDetections, float rowTolerance = 0.15f)
//        {
//            if (!personDetections.Any()) return new();

//            var sorted = personDetections
//                .OrderBy(d => d.BBox.Y + d.BBox.Height / 2f)
//                .ToList();

//            var rows = new List<List<Detection>>();
//            var currentRow = new List<Detection> { sorted[0] };

//            for (int i = 1; i < sorted.Count; i++)
//            {
//                float prevY = sorted[i - 1].BBox.Y + sorted[i - 1].BBox.Height / 2f;
//                float currY = sorted[i].BBox.Y + sorted[i].BBox.Height / 2f;
//                float avgH = (sorted[i - 1].BBox.Height + sorted[i].BBox.Height) / 2f;
//                float thr = avgH * rowTolerance + 30f;

//                if (Math.Abs(currY - prevY) <= thr)
//                    currentRow.Add(sorted[i]);
//                else
//                {
//                    rows.Add(currentRow);
//                    currentRow = new List<Detection> { sorted[i] };
//                }
//            }
//            rows.Add(currentRow);
//            return rows;
//        }

//        // ==================== PREPROCESSING ====================

//        private DenseTensor<float> PreprocessImage(Mat frame)
//        {
//            using var resized = new Mat();
//            Cv2.Resize(frame, resized, new OpenCvSharp.Size(_inputWidth, _inputHeight));
//            var tensor = new DenseTensor<float>(new[] { 1, 3, _inputHeight, _inputWidth });

//            for (int y = 0; y < _inputHeight; y++)
//                for (int x = 0; x < _inputWidth; x++)
//                {
//                    var p = resized.At<Vec3b>(y, x);
//                    tensor[0, 0, y, x] = p.Item2 / 255f;
//                    tensor[0, 1, y, x] = p.Item1 / 255f;
//                    tensor[0, 2, y, x] = p.Item0 / 255f;
//                }
//            return tensor;
//        }

//        private List<Detection> ParseOutput(float[] output, int imgW, int imgH, float conf)
//        {
//            var dets = new List<Detection>();
//            int nd = 8400, nc = 80;

//            for (int i = 0; i < nd; i++)
//            {
//                float x = output[i], y = output[i + nd],
//                      w = output[i + nd * 2], h = output[i + nd * 3];

//                float maxScore = 0; int cls = 0;
//                for (int c = 0; c < nc; c++)
//                {
//                    float s = output[i + nd * (4 + c)];
//                    if (s > maxScore) { maxScore = s; cls = c; }
//                }
//                if (maxScore < conf) continue;

//                float x1 = Math.Max(0, (x - w / 2) * imgW / _inputWidth);
//                float y1 = Math.Max(0, (y - h / 2) * imgH / _inputHeight);
//                float x2 = Math.Min(imgW, (x + w / 2) * imgW / _inputWidth);
//                float y2 = Math.Min(imgH, (y + h / 2) * imgH / _inputHeight);

//                if (x2 <= x1 || y2 <= y1) continue;

//                dets.Add(new Detection
//                {
//                    ClassId = cls,
//                    Confidence = maxScore,
//                    BBox = new Rect((int)x1, (int)y1, (int)(x2 - x1), (int)(y2 - y1))
//                });
//            }
//            return ApplyNMS(dets);
//        }

//        private List<Detection> ApplyNMS(List<Detection> dets, float iouThr = 0.45f)
//        {
//            var result = new List<Detection>();
//            var sorted = dets.OrderByDescending(d => d.Confidence).ToList();
//            while (sorted.Count > 0)
//            {
//                var best = sorted[0]; result.Add(best); sorted.RemoveAt(0);
//                sorted = sorted.Where(d => d.ClassId != best.ClassId
//                    || IoU(best.BBox, d.BBox) < iouThr).ToList();
//            }
//            return result;
//        }

//        private float IoU(Rect a, Rect b)
//        {
//            var ins = a.Intersect(b);
//            if (ins.Width <= 0 || ins.Height <= 0) return 0;
//            float ia = ins.Width * ins.Height;
//            float ua = a.Width * a.Height + b.Width * b.Height - ia;
//            return ua > 0 ? ia / ua : 0;
//        }

//        public void Dispose() => _inferenceSession?.Dispose();

//        // ==================== DETECTION CLASS ====================

//        public class Detection
//        {
//            public int ClassId { get; set; }
//            public float Confidence { get; set; }
//            public Rect BBox { get; set; }

//            public int TrackId { get; set; }
//            public bool IsInactive { get; set; } = false;
//            public float InactiveSeconds { get; set; } = 0f;
//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;
//            public int RowIndex { get; set; } = -1;

//            // Pose asosida to'ldiriladi
//            public string PersonState { get; set; } = "Yurib";

//            // Tracking uchun pose saqlanadi
//            public PoseDetector.PoseResult PoseResult { get; set; } = null;

//            public string GetPersonState() => PersonState;
//        }
//    }
//}







//using Microsoft.ML.OnnxRuntime;
//using Microsoft.ML.OnnxRuntime.Tensors;
//using OpenCvSharp;
//using System;
//using System.Collections.Generic;
//using System.Linq;

//namespace CameraApplication
//{
//    public class YOLODetector : IDisposable
//    {
//        private InferenceSession _inferenceSession;
//        private readonly int _inputWidth = 640;
//        private readonly int _inputHeight = 640;

//        private class TrackedPerson
//        {
//            public int Id { get; set; }
//            public Rect LastBBox { get; set; }
//            public string LastState { get; set; } = "";
//            public DateTime FirstSeenTime { get; set; } = DateTime.Now;
//            public DateTime LastActiveTime { get; set; } = DateTime.Now;
//            public bool IsInactive { get; set; } = false;
//            public DateTime LookingAwayStart { get; set; } = DateTime.Now;
//            public bool IsCurrentlyAway { get; set; } = false;
//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;
//            public int FrontalFrameCount { get; set; } = 0;
//            public DateTime? ResetStart { get; set; } = null;
//            public int AwayFrameCount { get; set; } = 0;
//            public DateTime AwayFrameStart { get; set; } = DateTime.Now;
//            public PointF LastCenter => new PointF(LastBBox.X + LastBBox.Width / 2f, LastBBox.Y + LastBBox.Height / 2f);
//        }

//        private List<TrackedPerson> _trackedPersons = new();
//        private int _nextPersonId = 1;
//        private DateTime? _redAlertStart = null;

//        private const float RED_ALERT_RESET_DELAY = 10f;
//        private const float INACTIVE_TIMEOUT_SECONDS = 30f;
//        private const float LOOKING_AWAY_TIMEOUT_SECONDS = 30f;     // asl qiymat
//        private const float MATCH_DISTANCE_THRESHOLD = 80f;
//        private const float MOVEMENT_THRESHOLD = 15f;
//        private const int REQUIRED_AWAY_FRAMES = 3;                 // 5 → 3
//        private const int REQUIRED_FRONTAL_FRAMES = 2;
//        private const float AWAY_CONFIRM_SECONDS = 1.5f;            // 3 → 1.5

//        public YOLODetector(string modelPath)
//        {
//            var opts = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
//            _inferenceSession = new InferenceSession(modelPath, opts);
//        }

//        public List<Detection> Detect(Mat frame, float confThreshold = 0.4f, List<PoseDetector.PoseResult> poses = null)
//        {
//            var inputTensor = PreprocessImage(frame);
//            var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor("images", inputTensor) };
//            using var results = _inferenceSession.Run(inputs);
//            var output = results.First().AsEnumerable<float>().ToArray();
//            var detections = ParseOutput(output, frame.Width, frame.Height, confThreshold);

//            if (poses != null && poses.Count > 0)
//                MatchPosesToDetections(detections, poses);

//            UpdateTracking(detections, poses);
//            return detections;
//        }

//        private void MatchPosesToDetections(List<Detection> detections, List<PoseDetector.PoseResult> poses)
//        {
//            foreach (var det in detections.Where(d => d.ClassId == 0))
//            {
//                PoseDetector.PoseResult best = null;
//                float bestIoU = 0.3f;
//                foreach (var pose in poses)
//                {
//                    float iou = IoU(det.BBox, pose.BBox);
//                    if (iou > bestIoU) { bestIoU = iou; best = pose; }
//                }
//                if (best != null)
//                {
//                    det.PersonState = best.GetState();
//                    det.PoseResult = best;
//                }
//                else
//                {
//                    det.PersonState = FallbackState(det.BBox);
//                }
//            }
//        }

//        private static string FallbackState(Rect bbox)
//        {
//            float ratio = (float)bbox.Height / Math.Max(bbox.Width, 1);
//            if (ratio < 1.1f) return "O'tirgan";
//            if (ratio > 1.6f) return "Tik";
//            return "Yurib";
//        }

//        private void UpdateTracking(List<Detection> detections, List<PoseDetector.PoseResult> poses)
//        {
//            bool anyRedAlert = _trackedPersons.Any(tp => tp.IsLookingAway || tp.IsInactive);
//            if (anyRedAlert)
//            {
//                if (_redAlertStart == null) _redAlertStart = DateTime.Now;
//                if ((DateTime.Now - _redAlertStart.Value).TotalSeconds >= RED_ALERT_RESET_DELAY)
//                {
//                    _trackedPersons.Clear();
//                    _nextPersonId = 1;
//                    _redAlertStart = null;
//                }
//            }
//            else _redAlertStart = null;

//            var personDets = detections.Where(d => d.ClassId == 0).ToList();
//            var matchedIds = new HashSet<int>();

//            foreach (var det in personDets)
//            {
//                var center = new PointF(det.BBox.X + det.BBox.Width / 2f, det.BBox.Y + det.BBox.Height / 2f);
//                TrackedPerson best = null;
//                float bestDist = MATCH_DISTANCE_THRESHOLD;

//                foreach (var tp in _trackedPersons)
//                {
//                    if (matchedIds.Contains(tp.Id)) continue;
//                    float d = Dist(center, tp.LastCenter);
//                    if (d < bestDist) { bestDist = d; best = tp; }
//                }

//                if (best != null)
//                {
//                    // HARAKAT / INACTIVE
//                    float movement = Dist(center, best.LastCenter);
//                    string newState = det.PersonState;
//                    bool moving = movement > MOVEMENT_THRESHOLD;
//                    bool stChanged = newState != best.LastState && (newState == "Tik" || newState == "Yurib");

//                    if (moving || stChanged)
//                    {
//                        best.LastActiveTime = DateTime.Now;
//                        best.IsInactive = false;
//                    }
//                    else
//                    {
//                        double sec = (DateTime.Now - best.LastActiveTime).TotalSeconds;
//                        bool isAway = best.IsCurrentlyAway || best.IsLookingAway;
//                        best.IsInactive = sec >= INACTIVE_TIMEOUT_SECONDS && isAway;
//                    }

//                    // ==================== BOSH YO'NALISHI (TUZATILGAN) ====================
//                    int headDir = det.PoseResult != null ? det.PoseResult.GetHeadDirection() : 0;

//                    if (headDir == 1) // To'g'ri
//                    {
//                        best.FrontalFrameCount++;
//                        best.AwayFrameCount = Math.Max(0, best.AwayFrameCount - 2); // sekin kamaytirish
//                        if (best.FrontalFrameCount >= REQUIRED_FRONTAL_FRAMES)
//                        {
//                            best.IsCurrentlyAway = false;
//                            best.IsLookingAway = false;
//                            best.LookingAwaySeconds = 0f;
//                            best.LookingAwayStart = DateTime.Now;
//                            best.IsInactive = false;
//                        }
//                    }
//                    else if (headDir == -1) // Yon/Orqa
//                    {
//                        if (best.AwayFrameCount == 0)
//                            best.AwayFrameStart = DateTime.Now;

//                        best.AwayFrameCount++;
//                        best.FrontalFrameCount = 0;

//                        double awayConfirmSec = (DateTime.Now - best.AwayFrameStart).TotalSeconds;
//                        bool awayConfirmed = best.AwayFrameCount >= REQUIRED_AWAY_FRAMES && awayConfirmSec >= AWAY_CONFIRM_SECONDS;

//                        if (awayConfirmed)
//                        {
//                            if (!best.IsCurrentlyAway)
//                            {
//                                best.LookingAwayStart = DateTime.Now;
//                                best.IsCurrentlyAway = true;
//                            }
//                            double awaySec = (DateTime.Now - best.LookingAwayStart).TotalSeconds;
//                            best.LookingAwaySeconds = (float)awaySec;
//                            best.IsLookingAway = awaySec >= LOOKING_AWAY_TIMEOUT_SECONDS;
//                        }
//                    }
//                    // headDir == 0 → hech narsa o'zgartirmaymiz (hysteresis)

//                    best.FrontalFrameCount = Math.Min(best.FrontalFrameCount, REQUIRED_FRONTAL_FRAMES + 10);
//                    best.AwayFrameCount = Math.Min(best.AwayFrameCount, REQUIRED_AWAY_FRAMES + 10);

//                    // Track yangilash
//                    best.LastBBox = det.BBox;
//                    best.LastState = newState;
//                    matchedIds.Add(best.Id);
//                    det.TrackId = best.Id;
//                    det.IsInactive = best.IsInactive;
//                    det.InactiveSeconds = (float)(DateTime.Now - best.LastActiveTime).TotalSeconds;
//                    det.IsLookingAway = best.IsLookingAway;
//                    det.LookingAwaySeconds = best.LookingAwaySeconds;
//                }
//                else
//                {
//                    // Yangi odam
//                    var np = new TrackedPerson
//                    {
//                        Id = _nextPersonId++,
//                        LastBBox = det.BBox,
//                        LastState = det.PersonState,
//                        LastActiveTime = DateTime.Now,
//                        LookingAwayStart = DateTime.Now,
//                        AwayFrameStart = DateTime.Now,
//                        FirstSeenTime = DateTime.Now
//                    };
//                    _trackedPersons.Add(np);
//                    matchedIds.Add(np.Id);
//                    det.TrackId = np.Id;
//                    det.IsInactive = false;
//                    det.IsLookingAway = false;
//                    det.LookingAwaySeconds = 0f;
//                }
//            }

//            _trackedPersons.RemoveAll(tp => !matchedIds.Contains(tp.Id) &&
//                (DateTime.Now - tp.LastActiveTime).TotalSeconds > 5);
//        }





//        private static float Dist(PointF a, PointF b)
//        {
//            float dx = a.X - b.X, dy = a.Y - b.Y;
//            return (float)Math.Sqrt(dx * dx + dy * dy);
//        }

//        public static List<List<Detection>> GroupIntoRows(List<Detection> personDetections, float rowTolerance = 0.15f)
//        {
//            if (!personDetections.Any()) return new();
//            var sorted = personDetections.OrderBy(d => d.BBox.Y + d.BBox.Height / 2f).ToList();
//            var rows = new List<List<Detection>>();
//            var currentRow = new List<Detection> { sorted[0] };
//            for (int i = 1; i < sorted.Count; i++)
//            {
//                float prevY = sorted[i - 1].BBox.Y + sorted[i - 1].BBox.Height / 2f;
//                float currY = sorted[i].BBox.Y + sorted[i].BBox.Height / 2f;
//                float avgH = (sorted[i - 1].BBox.Height + sorted[i].BBox.Height) / 2f;
//                float thr = avgH * rowTolerance + 30f;
//                if (Math.Abs(currY - prevY) <= thr)
//                    currentRow.Add(sorted[i]);
//                else
//                {
//                    rows.Add(currentRow);
//                    currentRow = new List<Detection> { sorted[i] };
//                }
//            }
//            rows.Add(currentRow);
//            return rows;
//        }

//        private DenseTensor<float> PreprocessImage(Mat frame)
//        {
//            using var resized = new Mat();
//            Cv2.Resize(frame, resized, new OpenCvSharp.Size(_inputWidth, _inputHeight));
//            var tensor = new DenseTensor<float>(new[] { 1, 3, _inputHeight, _inputWidth });
//            for (int y = 0; y < _inputHeight; y++)
//                for (int x = 0; x < _inputWidth; x++)
//                {
//                    var p = resized.At<Vec3b>(y, x);
//                    tensor[0, 0, y, x] = p.Item2 / 255f;
//                    tensor[0, 1, y, x] = p.Item1 / 255f;
//                    tensor[0, 2, y, x] = p.Item0 / 255f;
//                }
//            return tensor;
//        }

//        private List<Detection> ParseOutput(float[] output, int imgW, int imgH, float conf)
//        {
//            var dets = new List<Detection>();
//            int nd = 8400, nc = 80;
//            for (int i = 0; i < nd; i++)
//            {
//                float x = output[i], y = output[i + nd], w = output[i + nd * 2], h = output[i + nd * 3];
//                float maxScore = 0; int cls = 0;
//                for (int c = 0; c < nc; c++)
//                {
//                    float s = output[i + nd * (4 + c)];
//                    if (s > maxScore) { maxScore = s; cls = c; }
//                }
//                if (maxScore < conf) continue;

//                float x1 = Math.Max(0, (x - w / 2) * imgW / _inputWidth);
//                float y1 = Math.Max(0, (y - h / 2) * imgH / _inputHeight);
//                float x2 = Math.Min(imgW, (x + w / 2) * imgW / _inputWidth);
//                float y2 = Math.Min(imgH, (y + h / 2) * imgH / _inputHeight);
//                if (x2 <= x1 || y2 <= y1) continue;

//                dets.Add(new Detection
//                {
//                    ClassId = cls,
//                    Confidence = maxScore,
//                    BBox = new Rect((int)x1, (int)y1, (int)(x2 - x1), (int)(y2 - y1))
//                });
//            }
//            return ApplyNMS(dets);
//        }

//        private List<Detection> ApplyNMS(List<Detection> dets, float iouThr = 0.45f)
//        {
//            var result = new List<Detection>();
//            var sorted = dets.OrderByDescending(d => d.Confidence).ToList();
//            while (sorted.Count > 0)
//            {
//                var best = sorted[0]; result.Add(best); sorted.RemoveAt(0);
//                sorted = sorted.Where(d => d.ClassId != best.ClassId || IoU(best.BBox, d.BBox) < iouThr).ToList();
//            }
//            return result;
//        }

//        private float IoU(Rect a, Rect b)
//        {
//            var ins = a.Intersect(b);
//            if (ins.Width <= 0 || ins.Height <= 0) return 0;
//            float ia = ins.Width * ins.Height;
//            float ua = a.Width * a.Height + b.Width * b.Height - ia;
//            return ua > 0 ? ia / ua : 0;
//        }

//        public void Dispose() => _inferenceSession?.Dispose();

//        public class Detection
//        {
//            public int ClassId { get; set; }
//            public float Confidence { get; set; }
//            public Rect BBox { get; set; }
//            public int TrackId { get; set; }
//            public bool IsInactive { get; set; } = false;
//            public float InactiveSeconds { get; set; } = 0f;
//            public bool IsLookingAway { get; set; } = false;
//            public float LookingAwaySeconds { get; set; } = 0f;
//            public int RowIndex { get; set; } = -1;
//            public string PersonState { get; set; } = "Yurib";
//            public PoseDetector.PoseResult PoseResult { get; set; } = null;
//            public string GetPersonState() => PersonState;
//        }
//    }
//}







using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CameraApplication
{
    public class YOLODetector : IDisposable
    {
        private InferenceSession _inferenceSession;
        private readonly int _inputWidth = 640;
        private readonly int _inputHeight = 640;

        private class TrackedPerson
        {
            public int Id { get; set; }
            public Rect LastBBox { get; set; }
            public string LastState { get; set; } = "";
            public DateTime LastActiveTime { get; set; } = DateTime.Now;
            public PointF LastCenter => new PointF(LastBBox.X + LastBBox.Width / 2f, LastBBox.Y + LastBBox.Height / 2f);
        }

        private List<TrackedPerson> _trackedPersons = new();
        private int _nextPersonId = 1;

        private const float MATCH_DISTANCE_THRESHOLD = 80f;
        private const float MOVEMENT_THRESHOLD = 15f;

        public YOLODetector(string modelPath)
        {
            var opts = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
            _inferenceSession = new InferenceSession(modelPath, opts);
        }

        public List<Detection> Detect(Mat frame, float confThreshold = 0.4f, List<PoseDetector.PoseResult> poses = null)
        {
            var inputTensor = PreprocessImage(frame);
            var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor("images", inputTensor) };
            using var results = _inferenceSession.Run(inputs);
            var output = results.First().AsEnumerable<float>().ToArray();
            var detections = ParseOutput(output, frame.Width, frame.Height, confThreshold);

            if (poses != null && poses.Count > 0)
                MatchPosesToDetections(detections, poses);

            UpdateTracking(detections);
            return detections;
        }

        private void MatchPosesToDetections(List<Detection> detections, List<PoseDetector.PoseResult> poses)
        {
            foreach (var det in detections.Where(d => d.ClassId == 0))
            {
                PoseDetector.PoseResult best = null;
                float bestIoU = 0.3f;
                foreach (var pose in poses)
                {
                    float iou = IoU(det.BBox, pose.BBox);
                    if (iou > bestIoU) { bestIoU = iou; best = pose; }
                }
                if (best != null)
                {
                    det.PersonState = best.GetState();
                    det.PoseResult = best;
                }
                else
                {
                    det.PersonState = FallbackState(det.BBox);
                }
            }
        }

        private static string FallbackState(Rect bbox)
        {
            float ratio = (float)bbox.Height / Math.Max(bbox.Width, 1);
            if (ratio < 1.1f) return "O'tirgan";
            if (ratio > 1.6f) return "Tik";
            return "Yurib";
        }

        private void UpdateTracking(List<Detection> detections)
        {
            var personDets = detections.Where(d => d.ClassId == 0).ToList();
            var matchedIds = new HashSet<int>();

            foreach (var det in personDets)
            {
                var center = new PointF(det.BBox.X + det.BBox.Width / 2f, det.BBox.Y + det.BBox.Height / 2f);
                TrackedPerson best = null;
                float bestDist = MATCH_DISTANCE_THRESHOLD;

                foreach (var tp in _trackedPersons)
                {
                    if (matchedIds.Contains(tp.Id)) continue;
                    float d = Dist(center, tp.LastCenter);
                    if (d < bestDist) { bestDist = d; best = tp; }
                }

                if (best != null)
                {
                    float movement = Dist(center, best.LastCenter);
                    string newState = det.PersonState;
                    bool moving = movement > MOVEMENT_THRESHOLD;
                    bool stChanged = newState != best.LastState && (newState == "Tik" || newState == "Yurib");

                    if (moving || stChanged)
                        best.LastActiveTime = DateTime.Now;

                    best.LastBBox = det.BBox;
                    best.LastState = newState;
                    matchedIds.Add(best.Id);
                    det.TrackId = best.Id;
                }
                else
                {
                    var np = new TrackedPerson
                    {
                        Id = _nextPersonId++,
                        LastBBox = det.BBox,
                        LastState = det.PersonState,
                        LastActiveTime = DateTime.Now
                    };
                    _trackedPersons.Add(np);
                    matchedIds.Add(np.Id);
                    det.TrackId = np.Id;
                }
            }

            _trackedPersons.RemoveAll(tp => !matchedIds.Contains(tp.Id) &&
                (DateTime.Now - tp.LastActiveTime).TotalSeconds > 5);
        }

        private static float Dist(PointF a, PointF b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public static List<List<Detection>> GroupIntoRows(List<Detection> personDetections, float rowTolerance = 0.15f)
        {
            if (!personDetections.Any()) return new();
            var sorted = personDetections.OrderBy(d => d.BBox.Y + d.BBox.Height / 2f).ToList();
            var rows = new List<List<Detection>>();
            var currentRow = new List<Detection> { sorted[0] };
            for (int i = 1; i < sorted.Count; i++)
            {
                float prevY = sorted[i - 1].BBox.Y + sorted[i - 1].BBox.Height / 2f;
                float currY = sorted[i].BBox.Y + sorted[i].BBox.Height / 2f;
                float avgH = (sorted[i - 1].BBox.Height + sorted[i].BBox.Height) / 2f;
                float thr = avgH * rowTolerance + 30f;
                if (Math.Abs(currY - prevY) <= thr)
                    currentRow.Add(sorted[i]);
                else
                {
                    rows.Add(currentRow);
                    currentRow = new List<Detection> { sorted[i] };
                }
            }
            rows.Add(currentRow);
            return rows;
        }

        private DenseTensor<float> PreprocessImage(Mat frame)
        {
            using var resized = new Mat();
            Cv2.Resize(frame, resized, new OpenCvSharp.Size(_inputWidth, _inputHeight));
            var tensor = new DenseTensor<float>(new[] { 1, 3, _inputHeight, _inputWidth });
            for (int y = 0; y < _inputHeight; y++)
                for (int x = 0; x < _inputWidth; x++)
                {
                    var p = resized.At<Vec3b>(y, x);
                    tensor[0, 0, y, x] = p.Item2 / 255f;
                    tensor[0, 1, y, x] = p.Item1 / 255f;
                    tensor[0, 2, y, x] = p.Item0 / 255f;
                }
            return tensor;
        }

        private List<Detection> ParseOutput(float[] output, int imgW, int imgH, float conf)
        {
            var dets = new List<Detection>();
            int nd = 8400, nc = 80;
            for (int i = 0; i < nd; i++)
            {
                float x = output[i], y = output[i + nd], w = output[i + nd * 2], h = output[i + nd * 3];
                float maxScore = 0; int cls = 0;
                for (int c = 0; c < nc; c++)
                {
                    float s = output[i + nd * (4 + c)];
                    if (s > maxScore) { maxScore = s; cls = c; }
                }
                if (maxScore < conf) continue;

                float x1 = Math.Max(0, (x - w / 2) * imgW / _inputWidth);
                float y1 = Math.Max(0, (y - h / 2) * imgH / _inputHeight);
                float x2 = Math.Min(imgW, (x + w / 2) * imgW / _inputWidth);
                float y2 = Math.Min(imgH, (y + h / 2) * imgH / _inputHeight);
                if (x2 <= x1 || y2 <= y1) continue;

                dets.Add(new Detection
                {
                    ClassId = cls,
                    Confidence = maxScore,
                    BBox = new Rect((int)x1, (int)y1, (int)(x2 - x1), (int)(y2 - y1))
                });
            }
            return ApplyNMS(dets);
        }

        private List<Detection> ApplyNMS(List<Detection> dets, float iouThr = 0.45f)
        {
            var result = new List<Detection>();
            var sorted = dets.OrderByDescending(d => d.Confidence).ToList();
            while (sorted.Count > 0)
            {
                var best = sorted[0]; result.Add(best); sorted.RemoveAt(0);
                sorted = sorted.Where(d => d.ClassId != best.ClassId || IoU(best.BBox, d.BBox) < iouThr).ToList();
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

        public void Dispose() => _inferenceSession?.Dispose();

        public class Detection
        {
            public int ClassId { get; set; }
            public float Confidence { get; set; }
            public Rect BBox { get; set; }
            public int TrackId { get; set; }
            public int RowIndex { get; set; } = -1;
            public string PersonState { get; set; } = "Yurib";
            public PoseDetector.PoseResult PoseResult { get; set; } = null;
            public string GetPersonState() => PersonState;
        }
    }
}