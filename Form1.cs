using Guna.UI2.WinForms;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using OpenCvSharp.Extensions;

namespace CameraApplication
{
    public partial class Form1 : Form
    {
        private YOLODetector _detector;
        private PoseDetector _poseDetector;
        private VideoCapture _camera;
        private VideoWriter? _videoWriter;
        private CancellationTokenSource? _cts;
        private bool _isRecording = false;
        private bool _isStreaming = false;

        // Stats
        private int _peopleCount, _phoneCount, _sittingCount, _standingCount,
                    _walkingCount, _rowCount;

        private string _currentVideoPath;
        private readonly string _saveDirectory = @"D:\Camera_videos";

        private PictureBox _cameraDisplay;
        private Label _lblStats;

        private static readonly Scalar[] ROW_COLORS =
        {
            new Scalar(0, 255, 0),
            new Scalar(255, 165, 0),
            new Scalar(0, 255, 255),
            new Scalar(255, 0, 255),
            new Scalar(255, 255, 0),
        };

        public Form1()
        {
            InitializeComponent();
            InitializeYOLO();
            InitializePoseDetector();
            SetupCameraDisplay();
        }

        private void InitializeYOLO()
        {
            try
            {
                //string path = Path.Combine(Application.StartupPath, "yolov8n.onnx");
                string path = Path.Combine(Application.StartupPath, "AllONNX", "yolov8n.onnx");
                if (!File.Exists(path))
                {
                    MessageBox.Show($"ONNX model topilmadi:\n{path}", "Xato",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                _detector = new YOLODetector(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"YOLO model yuklanmadi: {ex.Message}", "Xato",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void InitializePoseDetector()
        {
            try
            {
               // string path = Path.Combine(Application.StartupPath, "yolov8n-pose.onnx");
                string path = Path.Combine(Application.StartupPath, "AllONNX", "yolov8n-pose.onnx");
                if (!File.Exists(path))
                {
                    MessageBox.Show($"Pose modeli topilmadi:\n{path}\n\nHolat va bosh yo'nalish aniqlanmaydi.",
                        "Ogohlantirish", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _poseDetector = new PoseDetector(path);
                Console.WriteLine("Pose detector yuklandi.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"PoseDetector yuklanmadi: {ex.Message}");
            }
        }

        private void SetupCameraDisplay()
        {
            _cameraDisplay = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Black
            };
            camera_guna2Panel1.Controls.Add(_cameraDisplay);

            _lblStats = new Label
            {
                AutoSize = false,
                Size = new System.Drawing.Size(240, 210),
                Location = new System.Drawing.Point(10, 10),
                BackColor = Color.FromArgb(160, 0, 0, 0),
                ForeColor = Color.Yellow,
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                Text = ""
            };
            _cameraDisplay.Controls.Add(_lblStats);
            _lblStats.BringToFront();

            Directory.CreateDirectory(_saveDirectory);
        }

        // ==================== KAMERA TOPISH ====================

        private int FindCamera()
        {
            var available = new List<int>();
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    using var test = new VideoCapture(i);
                    if (test.IsOpened()) available.Add(i);
                }
                catch { }
            }

            if (available.Count == 0) return -1;
            if (available.Count == 1) return available[0];

            var form = new Form
            {
                Text = "Kamera tanlash",
                Size = new System.Drawing.Size(320, 180),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false
            };
            var lbl = new Label { Text = "Qaysi kamerani ishlatmoqchisiz?", Location = new System.Drawing.Point(15, 15), AutoSize = true };
            var combo = new ComboBox { Location = new System.Drawing.Point(15, 45), Width = 270, DropDownStyle = ComboBoxStyle.DropDownList };
            for (int i = 0; i < available.Count; i++)
                combo.Items.Add($"Kamera {i + 1} (index: {available[i]})");
            combo.SelectedIndex = available.Count - 1;
            var btn = new Button { Text = "Tanlash", Location = new System.Drawing.Point(15, 85), Width = 270, Height = 35, DialogResult = DialogResult.OK };
            form.Controls.AddRange(new Control[] { lbl, combo, btn });
            form.AcceptButton = btn;
            if (form.ShowDialog() == DialogResult.OK) return available[combo.SelectedIndex];
            return available[available.Count - 1];
        }

        // ==================== KAMERA FUNKSIYALAR ====================

        private async Task StartStreaming()
        {
            try
            {
                int cameraIndex = FindCamera();
                if (cameraIndex < 0)
                {
                    MessageBox.Show("Hech qanday kamera topilmadi!", "Xato", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                _camera = new VideoCapture(cameraIndex);
                if (!_camera.IsOpened())
                {
                    MessageBox.Show($"Kamera ochilmadi! (index: {cameraIndex})", "Xato", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                _isStreaming = true;
                UpdateUI(streaming: true, recording: false);
                _cts = new CancellationTokenSource();
                await Task.Run(() => ProcessCamera(_cts.Token));
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Stream boshlashda xatolik: {ex.Message}", "Xato", MessageBoxButtons.OK, MessageBoxIcon.Error);
                StopStreaming();
            }
        }

        private void StopStreaming()
        {
            try
            {
                _cts?.Cancel();
                Thread.Sleep(100);
                _camera?.Release();
                _camera?.Dispose();
                _isStreaming = false;
                if (_isRecording) StopRecording();
                UpdateUI(streaming: false, recording: false);

                void ClearImage()
                {
                    var old = _cameraDisplay.Image;
                    _cameraDisplay.Image = null;
                    old?.Dispose();
                }
                if (_cameraDisplay.InvokeRequired) _cameraDisplay.Invoke((MethodInvoker)ClearImage);
                else ClearImage();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Stream to'xtatishda xatolik: {ex.Message}", "Xato", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void StartRecording()
        {
            try
            {
                int w = (int)_camera.Get(VideoCaptureProperties.FrameWidth);
                int h = (int)_camera.Get(VideoCaptureProperties.FrameHeight);
                _currentVideoPath = Path.Combine(_saveDirectory, $"monitoring_{DateTime.Now:yyyyMMdd_HHmmss}.avi");
                _videoWriter = new VideoWriter(_currentVideoPath, FourCC.XVID, 25, new OpenCvSharp.Size(w, h));
                if (!_videoWriter.IsOpened())
                {
                    MessageBox.Show("Video fayl ochilmadi!", "Xato", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                _isRecording = true;
                UpdateUI(streaming: true, recording: true);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Recording boshlashda xatolik: {ex.Message}", "Xato", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void StopRecording()
        {
            try
            {
                _videoWriter?.Release();
                _videoWriter?.Dispose();
                _videoWriter = null;
                _isRecording = false;
                UpdateUI(streaming: _isStreaming, recording: false);
                MessageBox.Show($"Video saqlandi:\n{_currentVideoPath}", "Muvaffaqiyat", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Recording to'xtatishda xatolik: {ex.Message}", "Xato", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ==================== ASOSIY KAMERA LOOP ====================

        private void ProcessCamera(CancellationToken token)
        {
            using var frame = new Mat();

            while (!token.IsCancellationRequested && _isStreaming)
            {
                try
                {
                    if (!_camera.Read(frame) || frame.Empty()) { Thread.Sleep(10); continue; }

                    // 1. Pose aniqlash
                    var poses = _poseDetector != null
                        ? _poseDetector.Detect(frame)
                        : new List<PoseDetector.PoseResult>();

                    // 2. YOLO detection + tracking
                    var detections = _detector.Detect(frame, 0.4f, poses);

                    _peopleCount = _phoneCount = _sittingCount = _standingCount = _walkingCount = 0;

                    // 3. Qatorlarga ajratish
                    var personDets = detections.Where(d => d.ClassId == 0).ToList();
                    var rows = YOLODetector.GroupIntoRows(personDets);
                    _rowCount = rows.Count;
                    for (int r = 0; r < rows.Count; r++)
                        foreach (var d in rows[r]) d.RowIndex = r;

                    // 4. Odamlarni chizish
                    foreach (var det in personDets)
                    {
                        _peopleCount++;
                        string state = det.GetPersonState();
                        if (state == "O'tirgan") _sittingCount++;
                        else if (state == "Tik") _standingCount++;
                        else if (state == "Yurib") _walkingCount++;

                        // Body bbox (ingichka, qator rangi)
                        int idx = det.RowIndex >= 0 ? det.RowIndex : 0;
                        Scalar bodyColor = ROW_COLORS[idx % ROW_COLORS.Length];
                        Cv2.Rectangle(frame, det.BBox, bodyColor, 1);

                        string bodyLbl = $"[Q{det.RowIndex + 1}] {state} {det.Confidence:P0}";
                        Cv2.PutText(frame, bodyLbl,
                            new OpenCvSharp.Point(det.BBox.X, det.BBox.Y - 5),
                            HersheyFonts.HersheySimplex, 0.48, bodyColor, 1);

                        Cv2.PutText(frame, $"#{det.TrackId}",
                            new OpenCvSharp.Point(det.BBox.X + 3, det.BBox.Y + 15),
                            HersheyFonts.HersheySimplex, 0.38, new Scalar(200, 200, 200), 1);

                        // ── PROFESSIONAL YUZ CHIZISH ──
                        if (det.PoseResult != null)
                            DrawFaceBox(frame, det.PoseResult);
                    }

                    // 5. Qator chiziqlari
                    DrawRowSeparators(frame, rows);

                    // 6. Telefonlar
                    foreach (var det in detections.Where(d => d.ClassId == 67))
                    {
                        _phoneCount++;
                        Cv2.Rectangle(frame, det.BBox, Scalar.Red, 2);
                        Cv2.PutText(frame, "Telefon",
                            new OpenCvSharp.Point(det.BBox.X, det.BBox.Y - 5),
                            HersheyFonts.HersheySimplex, 0.6, Scalar.Red, 2);
                    }

                    // 7. REC indikator
                    if (_isRecording && DateTime.Now.Millisecond < 500)
                    {
                        Cv2.Circle(frame, new OpenCvSharp.Point(frame.Width - 50, 30), 10, Scalar.Red, -1);
                        Cv2.PutText(frame, "REC",
                            new OpenCvSharp.Point(frame.Width - 100, 40),
                            HersheyFonts.HersheySimplex, 0.7, Scalar.Red, 2);
                    }

                    // 8. Video yozish
                    if (_isRecording && _videoWriter?.IsOpened() == true)
                    {
                        DrawStatsOnFrame(frame);
                        _videoWriter.Write(frame);
                    }

                    UpdateCameraDisplay(frame);
                    UpdateStatsDisplay();
                    Thread.Sleep(33);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Frame error: {ex.Message}");
                    Thread.Sleep(100);
                }
            }
        }

        // ==================== PROFESSIONAL YUZ CHIZISH ====================

        /// <summary>
        /// Har bir odam uchun yuz ustiga:
        ///   dir=+1 → Yashil burchakli kvadrat + nuqtalar + mesh chiziqlar
        ///   dir= 0 → Sariq burchakli kvadrat + nuqtalar (chiziqsiz)
        ///   dir=-1 → Qizil burchakli kvadrat (nuqtasiz)
        /// </summary>
        private void DrawFaceBox(Mat frame, PoseDetector.PoseResult pose)
        {
            var headKpIndices = new int[]
            {
                PoseDetector.KP.Nose,
                PoseDetector.KP.LEye, PoseDetector.KP.REye,
                PoseDetector.KP.LEar, PoseDetector.KP.REar
            };

            var validKps = headKpIndices
                .Select(i => new { Idx = i, Kp = pose.Get(i) })
                .Where(x => x.Kp.IsValid)
                .ToList();

            if (validKps.Count < 2) return;

            int dir = pose.GetHeadDirection();

            // Rang tanlash
            Scalar boxColor = dir == 1
                ? new Scalar(0, 255, 0)      // Yashil  — TO'G'RI
                : dir == 0
                ? new Scalar(0, 215, 255)    // Sariq   — YON
                : new Scalar(0, 0, 255);     // Qizil   — ORQA/PAST

            // Yuz bbox hisoblash (padding bilan)
            float minX = validKps.Min(x => x.Kp.X);
            float maxX = validKps.Max(x => x.Kp.X);
            float minY = validKps.Min(x => x.Kp.Y);
            float maxY = validKps.Max(x => x.Kp.Y);

            float spanX = Math.Max(maxX - minX, 30f);
            float spanY = Math.Max(maxY - minY, 20f);

            float padX = spanX * 0.55f + 15f;
            float padYtop = spanY * 0.80f + 20f;
            float padYbot = spanY * 0.45f + 10f;

            int fx1 = Math.Max(0, (int)(minX - padX));
            int fy1 = Math.Max(0, (int)(minY - padYtop));
            int fx2 = Math.Min(frame.Width - 1, (int)(maxX + padX));
            int fy2 = Math.Min(frame.Height - 1, (int)(maxY + padYbot));

            if (fx2 <= fx1 || fy2 <= fy1) return;

            int fw = fx2 - fx1;
            int fh = fy2 - fy1;

            // ── BURCHAKLI KVADRAT ─────────────────────────────────────────
            int cLen = Math.Max(Math.Min(fw, fh) / 5, 14);
            const int thick = 2;

            // Yuqori-chap
            Cv2.Line(frame, new OpenCvSharp.Point(fx1, fy1), new OpenCvSharp.Point(fx1 + cLen, fy1), boxColor, thick);
            Cv2.Line(frame, new OpenCvSharp.Point(fx1, fy1), new OpenCvSharp.Point(fx1, fy1 + cLen), boxColor, thick);
            // Yuqori-o'ng
            Cv2.Line(frame, new OpenCvSharp.Point(fx2, fy1), new OpenCvSharp.Point(fx2 - cLen, fy1), boxColor, thick);
            Cv2.Line(frame, new OpenCvSharp.Point(fx2, fy1), new OpenCvSharp.Point(fx2, fy1 + cLen), boxColor, thick);
            // Pastki-chap
            Cv2.Line(frame, new OpenCvSharp.Point(fx1, fy2), new OpenCvSharp.Point(fx1 + cLen, fy2), boxColor, thick);
            Cv2.Line(frame, new OpenCvSharp.Point(fx1, fy2), new OpenCvSharp.Point(fx1, fy2 - cLen), boxColor, thick);
            // Pastki-o'ng
            Cv2.Line(frame, new OpenCvSharp.Point(fx2, fy2), new OpenCvSharp.Point(fx2 - cLen, fy2), boxColor, thick);
            Cv2.Line(frame, new OpenCvSharp.Point(fx2, fy2), new OpenCvSharp.Point(fx2, fy2 - cLen), boxColor, thick);

            // ── YUZ NUQTALARI VA MESH (TO'G'RI va YON holda) ─────────────
            if (dir == 1)
            {
                // Mesh chiziqlar (nuqtalar ostida)
                DrawFaceMesh(frame, pose, boxColor);

                // Nuqtalar (ustida)
                foreach (var item in validKps)
                {
                    int px = (int)item.Kp.X;
                    int py = (int)item.Kp.Y;
                    Cv2.Circle(frame, new OpenCvSharp.Point(px, py), 5, boxColor, -1);
                    Cv2.Circle(frame, new OpenCvSharp.Point(px, py), 6, new Scalar(0, 0, 0), 1); // qora rim
                }
            }
            else if (dir == 0)
            {
                // Faqat nuqtalar (mesh yo'q)
                foreach (var item in validKps)
                {
                    Cv2.Circle(frame, new OpenCvSharp.Point((int)item.Kp.X, (int)item.Kp.Y), 4, boxColor, -1);
                    Cv2.Circle(frame, new OpenCvSharp.Point((int)item.Kp.X, (int)item.Kp.Y), 5, new Scalar(0, 0, 0), 1);
                }
            }
            // dir == -1 (ORQA): nuqta ham, mesh ham yo'q — faqat qizil kvadrat

            // ── YO'NALISH MATNI ───────────────────────────────────────────
            string dirText = dir == 1 ? "TO'G'RI" : dir == 0 ? "YON" : "ORQA";
            int txtX = fx1;
            int txtY = fy1 - 8;
            if (txtY < 16) txtY = fy2 + 18;

            int txtW = dirText.Length * 10 + 10;
            Cv2.Rectangle(frame, new Rect(txtX - 2, txtY - 15, txtW, 19), new Scalar(0, 0, 0), -1);
            Cv2.PutText(frame, dirText,
                new OpenCvSharp.Point(txtX, txtY),
                HersheyFonts.HersheySimplex, 0.52, boxColor, 2);
        }

        // ── Yuz mesh: nuqtalar orasidagi chiziqlar ────────────────────────
        private void DrawFaceMesh(Mat frame, PoseDetector.PoseResult pose, Scalar color)
        {
            // (A, B) juftligi — A dan B ga ingichka chiziq
            var connections = new (int, int)[]
            {
                (PoseDetector.KP.LEye,  PoseDetector.KP.REye),
                (PoseDetector.KP.LEye,  PoseDetector.KP.Nose),
                (PoseDetector.KP.REye,  PoseDetector.KP.Nose),
                (PoseDetector.KP.LEar,  PoseDetector.KP.LEye),
                (PoseDetector.KP.REar,  PoseDetector.KP.REye),
                (PoseDetector.KP.LEar,  PoseDetector.KP.Nose),
                (PoseDetector.KP.REar,  PoseDetector.KP.Nose),
            };

            // Chiziqlar biroz o'chiq rang bilan
            var dimColor = new Scalar(color.Val0 * 0.55, color.Val1 * 0.55, color.Val2 * 0.55);

            foreach (var (a, b) in connections)
            {
                var kpA = pose.Get(a);
                var kpB = pose.Get(b);
                if (!kpA.IsValid || !kpB.IsValid) continue;

                Cv2.Line(frame,
                    new OpenCvSharp.Point((int)kpA.X, (int)kpA.Y),
                    new OpenCvSharp.Point((int)kpB.X, (int)kpB.Y),
                    dimColor, 1, LineTypes.AntiAlias);
            }
        }

        // ==================== VIDEOGA STATISTIKA CHIZISH ====================

        private void DrawStatsOnFrame(Mat frame)
        {
            string[] labels = { "Odamlar", "Telefon", "O'tirgan", "Tik", "Yurib", "Qatorlar" };
            int[] values = { _peopleCount, _phoneCount, _sittingCount, _standingCount, _walkingCount, _rowCount };

            int x = 15, startY = 15, lineH = 26, boxW = 210, radius = 12;
            int boxH = labels.Length * lineH + 50;

            using var overlay = frame.Clone();
            var bgColor = new Scalar(90, 50, 20);
            Cv2.Rectangle(overlay, new Rect(x + radius, startY, boxW - 2 * radius, boxH), bgColor, -1);
            Cv2.Rectangle(overlay, new Rect(x, startY + radius, boxW, boxH - 2 * radius), bgColor, -1);
            Cv2.Circle(overlay, new OpenCvSharp.Point(x + radius, startY + radius), radius, bgColor, -1);
            Cv2.Circle(overlay, new OpenCvSharp.Point(x + boxW - radius, startY + radius), radius, bgColor, -1);
            Cv2.Circle(overlay, new OpenCvSharp.Point(x + radius, startY + boxH - radius), radius, bgColor, -1);
            Cv2.Circle(overlay, new OpenCvSharp.Point(x + boxW - radius, startY + boxH - radius), radius, bgColor, -1);
            Cv2.AddWeighted(overlay, 0.55, frame, 0.45, 0, frame);

            Cv2.PutText(frame, "MONITORING",
                new OpenCvSharp.Point(x + 30, startY + 22),
                HersheyFonts.HersheySimplex, 0.6, new Scalar(255, 255, 255), 2);
            Cv2.Line(frame,
                new OpenCvSharp.Point(x + 8, startY + 30),
                new OpenCvSharp.Point(x + boxW - 8, startY + 30),
                new Scalar(200, 180, 100), 1);

            int textY = startY + 52;
            for (int i = 0; i < labels.Length; i++)
            {
                if (i % 2 == 0)
                    Cv2.Rectangle(frame, new Rect(x + 6, textY - 16, boxW - 12, lineH), new Scalar(110, 70, 30), -1);
                Cv2.PutText(frame, labels[i] + ":",
                    new OpenCvSharp.Point(x + 10, textY),
                    HersheyFonts.HersheySimplex, 0.48, new Scalar(200, 200, 200), 1);
                string val = values[i].ToString();
                Cv2.PutText(frame, val,
                    new OpenCvSharp.Point(x + boxW - 10 - val.Length * 11, textY),
                    HersheyFonts.HersheySimplex, 0.52, new Scalar(0, 230, 255), 1);
                textY += lineH;
            }
            Cv2.Line(frame,
                new OpenCvSharp.Point(x + 8, textY - 8),
                new OpenCvSharp.Point(x + boxW - 8, textY - 8),
                new Scalar(200, 180, 100), 1);
            Cv2.PutText(frame, DateTime.Now.ToString("HH:mm:ss"),
                new OpenCvSharp.Point(x + 55, textY + 10),
                HersheyFonts.HersheySimplex, 0.58, new Scalar(100, 255, 180), 1);
        }

        // ==================== DRAW HELPERS ====================

        private void DrawRowSeparators(Mat frame, List<List<YOLODetector.Detection>> rows)
        {
            if (rows.Count <= 1) return;
            for (int r = 0; r < rows.Count - 1; r++)
            {
                float bottom = rows[r].Max(d => (float)(d.BBox.Y + d.BBox.Height));
                float top = rows[r + 1].Min(d => (float)d.BBox.Y);
                int sepY = (int)((bottom + top) / 2f);
                Scalar lc = ROW_COLORS[(r + 1) % ROW_COLORS.Length];
                Cv2.Line(frame,
                    new OpenCvSharp.Point(0, sepY),
                    new OpenCvSharp.Point(frame.Width, sepY),
                    lc, 1, LineTypes.AntiAlias);
                Cv2.PutText(frame, $"Qator {r + 2}",
                    new OpenCvSharp.Point(frame.Width - 90, sepY - 5),
                    HersheyFonts.HersheySimplex, 0.45, lc, 1);
            }
        }

        // ==================== UI ====================

        private void UpdateCameraDisplay(Mat frame)
        {
            try
            {
                var bmp = BitmapConverter.ToBitmap(frame);
                void Apply()
                {
                    var old = _cameraDisplay.Image;
                    _cameraDisplay.Image = bmp;
                    old?.Dispose();
                }
                if (_cameraDisplay.InvokeRequired) _cameraDisplay.Invoke((MethodInvoker)Apply);
                else Apply();
            }
            catch (Exception ex) { Console.WriteLine($"Display error: {ex.Message}"); }
        }

        private void UpdateStatsDisplay()
        {
            try
            {
                string txt =
                    $"👤 Odamlar:    {_peopleCount}\n" +
                    $"📱 Telefon:    {_phoneCount}\n" +
                    $"💺 O'tirgan:   {_sittingCount}\n" +
                    $"🧍 Tik:        {_standingCount}\n" +
                    $"🚶 Yurib:      {_walkingCount}\n" +
                    $"📊 Qatorlar:   {_rowCount}\n" +
                    $"⏱️ {DateTime.Now:HH:mm:ss}";

                void Apply() => _lblStats.Text = txt;
                if (_lblStats.InvokeRequired) _lblStats.Invoke((MethodInvoker)Apply);
                else Apply();
            }
            catch (Exception ex) { Console.WriteLine($"Stats error: {ex.Message}"); }
        }

        private void UpdateUI(bool streaming, bool recording)
        {
            if (this.InvokeRequired) { this.Invoke((MethodInvoker)(() => UpdateUI(streaming, recording))); return; }
            start_guna2ImageButton1.Enabled = streaming && !recording;
            end_guna2ImageButton2.Enabled = recording;
            stream_guna2ImageButton1.Enabled = true;
            history_guna2ImageButton3.Enabled = true;
        }

        // ==================== BUTTON EVENTS ====================

        private async void stream_guna2ImageButton1_Click(object sender, EventArgs e)
        {
            if (!_isStreaming) await StartStreaming();
            else StopStreaming();
        }

        private void start_guna2ImageButton1_Click(object sender, EventArgs e)
        {
            if (!_isStreaming) { MessageBox.Show("Avval stream'ni boshlang!", "Ogohlantirish", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (_isRecording) { MessageBox.Show("Video allaqachon yozilmoqda!", "Ogohlantirish", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            StartRecording();
        }

        private void end_guna2ImageButton2_Click(object sender, EventArgs e)
        {
            if (!_isRecording) { MessageBox.Show("Video yozilmayapti!", "Ogohlantirish", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            StopRecording();
        }

        private void history_guna2ImageButton3_Click(object sender, EventArgs e)
        {
            if (Directory.Exists(_saveDirectory))
            {
                try { System.Diagnostics.Process.Start("explorer.exe", _saveDirectory); }
                catch (Exception ex) { MessageBox.Show($"Papka ochilmadi: {ex.Message}", "Xato", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
            else
                MessageBox.Show("Hali birorta video saqlanmagan!", "Ma'lumot", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ==================== ESKI EVENTLAR ====================
        private void control_guna2CustomGradientPanel1_Paint(object sender, PaintEventArgs e) { }
        private void main_panel2_Paint(object sender, PaintEventArgs e) { }
        private void camera_guna2Panel1_Paint(object sender, PaintEventArgs e) { }
        private void stream_guna2PictureBox1_Click(object sender, EventArgs e) { }
        private void start_guna2PictureBox3_Click(object sender, EventArgs e) { }
        private void end_guna2PictureBox4_Click(object sender, EventArgs e) { }
        private void history_guna2PictureBox2_Click(object sender, EventArgs e) { }

        private void Form1_Load(object sender, EventArgs e)
        {
            stream_guna2ImageButton1.Cursor = Cursors.Hand;
            start_guna2ImageButton1.Cursor = Cursors.Hand;
            end_guna2ImageButton2.Cursor = Cursors.Hand;
            history_guna2ImageButton3.Cursor = Cursors.Hand;
            UpdateUI(streaming: false, recording: false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                StopStreaming();
                _detector?.Dispose();
                _poseDetector?.Dispose();
            }
            catch (Exception ex) { Console.WriteLine($"Cleanup: {ex.Message}"); }
            base.OnFormClosing(e);
        }
    }
}