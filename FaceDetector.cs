using CvPoint = OpenCvSharp.Point;
using CvSize = OpenCvSharp.Size;
using OpenCvSharp;
using OpenCvSharp.Dnn;
using System;
using System.Collections.Generic;

namespace CameraApplication
{
    /// <summary>
    /// YuNet ONNX yordamida yuz aniqlab, bosh yo'nalishini baholaydi.
    ///
    /// MUHIM XULOSA (video tahlilidan):
    /// - To'g'ri qaraganda yuzlar topiladi, yawRatio ~ 0.30-0.38
    /// - Yon/orqa qaraganda yuz UMUMAN topilmaydi (YuNet profil yuzni ko'rmaydi)
    /// - Shuning uchun: yuz topildi + ratio >= 0.25 → to'g'ri
    ///                  yuz topilmadi → yon/orqa
    ///                  yuz topildi + ratio < 0.25 → qisman yon (transition)
    /// </summary>
    public class FaceDetector : IDisposable
    {
        private Net _net;

        // YuNet scoring threshold - past qo'yilgan chunki
        // yaqin yuzlar ham aniqlansin
        private const float SCORE_THRESHOLD = 0.45f;

        // Ko'zlar masofasi / yuz kengligi
        // To'g'ri qaraganda: ~0.30-0.38 (ma'lumot asosida)
        // Qisman yon: 0.15-0.25
        // To'liq yon: yuz topilmaydi
        // Threshold 0.25 qo'yamiz — xavfsiz chegara
        private const float YAW_FRONTAL_THRESHOLD = 0.25f;

        public FaceDetector(string modelPath)
        {
            _net = CvDnn.ReadNet(modelPath);
            if (_net.Empty())
                throw new Exception($"YuNet modeli yuklanmadi: {modelPath}");
        }

        // ==================== NATIJA KLASSI ====================

        public class FaceResult
        {
            public Rect BBox { get; set; }
            public float Score { get; set; }
            /// <summary>
            /// true  = kameraga to'g'ri qarayapti (yawRatio >= 0.25)
            /// false = yon qarayapti (yawRatio kichik)
            /// </summary>
            public bool IsFrontal { get; set; }
            public float YawRatio { get; set; }

            public Point2f LeftEye { get; set; }
            public Point2f RightEye { get; set; }
            public Point2f Nose { get; set; }
            public Point2f MouthLeft { get; set; }
            public Point2f MouthRight { get; set; }
        }

        // ==================== DETECT ====================

        /// <summary>
        /// Frame dagi barcha yuzlarni topadi.
        /// Har biri uchun IsFrontal (to'g'ri/yon) baholanadi.
        /// </summary>
        public List<FaceResult> Detect(Mat frame)
        {
            var results = new List<FaceResult>();
            if (frame == null || frame.Empty()) return results;

            try
            {
                int w = frame.Width;
                int h = frame.Height;

                using var blob = CvDnn.BlobFromImage(frame, 1.0,
                    new CvSize(w, h), new Scalar(0, 0, 0),
                    swapRB: false, crop: false);

                _net.SetInput(blob, "input");

                // YuNet output: [1, N, 15]
                // [x, y, w, h,
                //  left_eye_x, left_eye_y,
                //  right_eye_x, right_eye_y,
                //  nose_x, nose_y,
                //  mouth_left_x, mouth_left_y,
                //  mouth_right_x, mouth_right_y,
                //  score]
                using var output = _net.Forward();
                if (output.Empty()) return results;

                int numFaces = output.Size(1);

                for (int i = 0; i < numFaces; i++)
                {
                    float score = output.At<float>(0, i, 14);
                    if (score < SCORE_THRESHOLD) continue;

                    float fx = output.At<float>(0, i, 0);
                    float fy = output.At<float>(0, i, 1);
                    float fw = output.At<float>(0, i, 2);
                    float fh = output.At<float>(0, i, 3);

                    var leftEye = new Point2f(output.At<float>(0, i, 4), output.At<float>(0, i, 5));
                    var rightEye = new Point2f(output.At<float>(0, i, 6), output.At<float>(0, i, 7));
                    var nose = new Point2f(output.At<float>(0, i, 8), output.At<float>(0, i, 9));
                    var mouthL = new Point2f(output.At<float>(0, i, 10), output.At<float>(0, i, 11));
                    var mouthR = new Point2f(output.At<float>(0, i, 12), output.At<float>(0, i, 13));

                    float faceWidth = Math.Max(fw, 1f);

                    // Ko'zlar orasidagi gorizontal masofa
                    float eyeDistX = Math.Abs(rightEye.X - leftEye.X);
                    float yawRatio = eyeDistX / faceWidth;

                    // Burun o'ng/chap ko'zdan qanchalik teng masofada?
                    // To'g'ri: burun ikki ko'z o'rtasida bo'ladi
                    float noseToCenterRatio = Math.Abs(nose.X - (leftEye.X + rightEye.X) / 2f) / faceWidth;

                    // To'g'ri deb hisoblash:
                    // 1) Ko'z masofasi yetarli (ikkala ko'z ham ko'rinadi)
                    // 2) Burun markazda (katta chetlanmagan)
                    bool isFrontal = (yawRatio >= YAW_FRONTAL_THRESHOLD)
                                  && (noseToCenterRatio < 0.25f);

                    int ix = Math.Max(0, (int)fx);
                    int iy = Math.Max(0, (int)fy);
                    int iw = Math.Min((int)fw, w - ix);
                    int ih = Math.Min((int)fh, h - iy);
                    if (iw <= 0 || ih <= 0) continue;

                    results.Add(new FaceResult
                    {
                        BBox = new Rect(ix, iy, iw, ih),
                        Score = score,
                        IsFrontal = isFrontal,
                        YawRatio = yawRatio,
                        LeftEye = leftEye,
                        RightEye = rightEye,
                        Nose = nose,
                        MouthLeft = mouthL,
                        MouthRight = mouthR
                    });
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"FaceDetector.Detect xatosi: {ex.Message}");
            }

            return results;
        }

        // ==================== YORDAMCHI ====================

        /// <summary>
        /// Odam BBox ning yuqori 60% qismida yuz topadi.
        /// null qaytarsa = yuz topilmadi (yon yoki orqa)
        /// </summary>
        public FaceResult FindFaceInPersonRegion(List<FaceResult> faces, Rect personBbox)
        {

            //int headX = Math.Max(0, personBbox.X - personBbox.Width / 4);
            //int headY = personBbox.Y;
            //int headW = personBbox.Width + personBbox.Width / 2;
            //int headH = (int)(personBbox.Height * 0.60f);
            //var headRegion = new Rect(headX, headY, headW, headH);

            //FaceResult best = null;
            //float bestScore = 0f;

            //foreach (var face in faces)
            //{
            //    var fc = new CvPoint(
            //        face.BBox.X + face.BBox.Width / 2,
            //        face.BBox.Y + face.BBox.Height / 2
            //    );
            //    if (headRegion.Contains(fc) && face.Score > bestScore)
            //    {
            //        bestScore = face.Score;
            //        best = face;
            //    }
            //}
            //return best;

            int headX = Math.Max(0, personBbox.X - personBbox.Width / 4);
            int headY = personBbox.Y;
            int headW = personBbox.Width + personBbox.Width / 2;
            int headH = (int)(personBbox.Height * 0.60f);
            var headRegion = new Rect(headX, headY, headW, headH);

            FaceResult best = null;
            float bestScore = 0f;
            float bestOverlap = 0f;

            foreach (var face in faces)
            {
                // Face BBox ni hisoblash (landmarklar asosida)
                float faceX = Math.Min(face.LeftEye.X, Math.Min(face.RightEye.X, face.Nose.X));
                float faceY = Math.Min(face.LeftEye.Y, Math.Min(face.RightEye.Y, face.Nose.Y));
                float faceW = Math.Max(face.LeftEye.X, Math.Max(face.RightEye.X, face.MouthRight.X)) - faceX;
                float faceH = Math.Max(face.MouthLeft.Y, face.MouthRight.Y) - faceY;

                var faceRect = new Rect((int)faceX, (int)faceY, (int)faceW, (int)faceH);

                // Head region bilan kesishish maydoni
                var intersection = Rect.Intersect(headRegion, faceRect);
                if (intersection.Width <= 0 || intersection.Height <= 0) continue;

                float overlap = (intersection.Width * intersection.Height) / (float)(faceRect.Width * faceRect.Height);

                // Overlap va score asosida eng yaxshisini tanlash
                if (overlap > 0.3f && face.Score > bestScore)
                {
                    bestScore = face.Score;
                    best = face;
                }
            }
            return best;
        }

        public void Dispose() => _net?.Dispose();
    }
}