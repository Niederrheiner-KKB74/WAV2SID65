using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Wav2Sid65
{
    sealed class Window : Form
    {
        static readonly Color Ink = Color.FromArgb(21, 40, 64);
        static readonly Color Accent = Color.FromArgb(0, 111, 108);
        readonly Button open = ActionButton("WAV öffnen ...", Accent);
        readonly Button save = ActionButton("CSV speichern ...", Ink);
        readonly Button midi = ActionButton("MIDI speichern ...", Accent);
        readonly Button separate = ActionButton("KI-Spuren trennen", Accent);
        readonly Button play = ActionButton("Anhören", Ink);
        readonly Button stop = ActionButton("Stopp", Ink);
        readonly Button folder = ActionButton("Spurordner", Ink);
        readonly ComboBox tracks = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 176, Margin = new Padding(12, 9, 12, 0) };
        string original, directory;
        CancellationTokenSource cancellation;
        bool updating, installing;

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern bool PlaySound(string file, IntPtr module, int flags);
        readonly CheckBox poly = new CheckBox { Text = "Mehrstimmig", Checked = true,
            AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(6, 0, 14, 0) };
        readonly Label summary = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true, Text = "WAV-Datei öffnen oder hier ablegen. Für eine einzelne Melodie „Mehrstimmig“ abwählen." };
        readonly DataGridView grid = new DataGridView();
        Analysis result;
        string source;

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var window = new Window();
            if (args.Length != 0) window.Shown += delegate { window.Analyze(args[0]); };
            Application.Run(window);
        }

        static Button ActionButton(string text, Color color)
        {
            var b = new Button { Text = text, AutoSize = true, BackColor = color, ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat, Padding = new Padding(12, 4, 12, 4), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        Window()
        {
            Text = "WAV2SID65  ·  Stage 1c";
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            ForeColor = Ink;
            BackColor = Color.FromArgb(241, 245, 249);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(960, 610);
            MinimumSize = new Size(840, 380);
            Padding = new Padding(20);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, RowCount = 1 };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.Controls.Add(new Label { Text = "WAV2SID65", Font = new Font("Segoe UI", 19, FontStyle.Bold),
                ForeColor = Ink, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            bar.Controls.Add(poly, 1, 0);
            bar.Controls.Add(open, 2, 0);
            bar.Controls.Add(save, 3, 0);
            bar.Controls.Add(midi, 4, 0);
            layout.Controls.Add(bar, 0, 0);
            var audio = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
            audio.Controls.AddRange(new Control[] { separate, tracks, play, stop, folder });
            layout.Controls.Add(audio, 0, 1);
            layout.Controls.Add(summary, 0, 2);
            SetupTable();
            layout.Controls.Add(grid, 0, 3);
            layout.Controls.Add(new Label { AutoSize = true, Padding = new Padding(0, 10, 0, 0),
                Text = "A4 = 440 Hz    ·    B entspricht dem deutschen H    ·    Zeiten in Sekunden    ·    Bis zu sechs Töne gleichzeitig" }, 0, 4);
            Controls.Add(layout);

            save.Enabled = midi.Enabled = false;
            SetTracks(null);
            EnableAudio();
            separate.Click += delegate { Separate(); };
            tracks.SelectedIndexChanged += delegate { if (!updating) SelectTrack(); };
            play.Click += delegate {
                if (!PlaySound(source, IntPtr.Zero, 0x20003))
                    MessageBox.Show(this, "Dieses WAV-Format kann Windows hier nicht wiedergeben.");
            };
            stop.Click += delegate { StopAudio(); };
            folder.Click += delegate {
                if (Directory.Exists(directory)) Process.Start("explorer.exe", "\"" + directory + "\"");
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                StopAudio();
                if (cancellation != null) { e.Cancel = true; CancelSeparation(); }
            };
            poly.CheckedChanged += delegate {
                UpdateMode();
                if (!updating && source != null) AnalyzeCurrent(source);
            };
            open.Click += delegate {
                using (var dialog = new OpenFileDialog { Filter = "WAV-Dateien (*.wav)|*.wav|Alle Dateien (*.*)|*.*" })
                    if (dialog.ShowDialog(this) == DialogResult.OK) Analyze(dialog.FileName);
            };
            save.Click += delegate { Export(false); };
            midi.Click += delegate { Export(true); };
            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs e) {
                if (open.Enabled && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object sender, DragEventArgs e) {
                var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (paths.Length == 1) Analyze(paths[0]);
                else MessageBox.Show(this, "Bitte eine einzelne WAV-Datei ablegen.");
            };
        }

        void SetupTable()
        {
            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.RowHeadersVisible = grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = grid.MultiSelect = grid.AutoGenerateColumns = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = BackColor;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Ink;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            grid.ColumnHeadersHeight = 38;
            grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(201, 239, 234);
            grid.DefaultCellStyle.SelectionForeColor = Ink;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
            grid.RowTemplate.Height = 31;
            Column("Start", "Start", "F3");
            Column("Ende", "End", "F3");
            Column("Dauer", "Duration", "F3");
            Column("Note", "Name", "");
            Column("MIDI", "Midi", "");
            Column("Hz", "Hz", "F2");
            Column("Cent", "Cents", "+0.0;-0.0;0.0");
            Column("Periodizität", "Periodicity", "P0");
            Column("dBFS", "LevelDb", "F1");
            UpdateMode();
            grid.Columns[3].DefaultCellStyle.ForeColor = Accent;
            grid.Columns[3].DefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
        }

        void UpdateMode()
        {
            grid.Columns[7].Visible = !poly.Checked;
            grid.Columns[8].Visible = poly.Checked;
        }

        void Column(string title, string property, string format)
        {
            var col = new DataGridViewTextBoxColumn { HeaderText = title, DataPropertyName = property,
                SortMode = DataGridViewColumnSortMode.NotSortable };
            col.DefaultCellStyle.Format = format;
            grid.Columns.Add(col);
        }

        void StopAudio() { PlaySound(null, IntPtr.Zero, 0); }

        void SetTracks(string path)
        {
            updating = true;
            directory = path;
            tracks.Items.Clear();
            tracks.Items.Add("Original");
            if (path != null) tracks.Items.AddRange(new object[] { "Gesang", "Bass", "Schlagzeug", "Übrige Instrumente" });
            tracks.SelectedIndex = 0;
            updating = false;
        }

        void EnableAudio()
        {
            separate.Enabled = !installing && (!Separation.Installed || original != null);
            separate.Text = Separation.Installed ? "KI-Spuren trennen" : "KI einrichten ...";
            tracks.Enabled = folder.Enabled = directory != null;
            play.Enabled = stop.Enabled = source != null;
        }

        void Analyze(string path)
        {
            if (!open.Enabled) return;
            original = Path.GetFullPath(path);
            string existing = Separation.DefaultTarget(original);
            bool complete = Array.TrueForAll(Separation.Names, n => File.Exists(Path.Combine(existing, n + ".wav"))
                && File.GetLastWriteTimeUtc(Path.Combine(existing, n + ".wav")) >= File.GetLastWriteTimeUtc(original));
            SetTracks(complete ? existing : null);
            AnalyzeCurrent(original);
        }

        void SelectTrack()
        {
            int i = tracks.SelectedIndex;
            if (i < 0 || !open.Enabled) return;
            string path = i == 0 ? original : Path.Combine(directory, Separation.Names[i-1] + ".wav");
            updating = true;
            poly.Checked = i == 0 || i == 4;
            updating = false;
            AnalyzeCurrent(path);
        }

        void CancelSeparation()
        {
            cancellation.Cancel();
            separate.Enabled = false;
            summary.Text = "Abbruch nach dem laufenden Abschnitt ...";
        }

        async void Separate()
        {
            if (cancellation != null) { CancelSeparation(); return; }
            if (!Separation.Installed)
            {
                if (MessageBox.Show(this, "Python, CPU-Pakete und Hybrid Demucs lokal im Projekt einrichten? " +
                    "Der einmalige Download benötigt mehrere hundert MB. Deine Aufnahme bleibt auf diesem PC.",
                    "KI einrichten", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                installing = true;
                separate.Enabled = false;
                try
                {
                    string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
                    var info = new ProcessStartInfo(Path.Combine(root, "KI-einrichten.cmd"), "--batch") {
                        WorkingDirectory = root, UseShellExecute = true };
                    using (var setup = Process.Start(info)) await Task.Run(() => setup.WaitForExit());
                    if (!Separation.Installed)
                        MessageBox.Show(this, "Einrichtung fehlgeschlagen. KI-einrichten.cmd für Details direkt starten.");
                }
                catch (Exception e) { MessageBox.Show(this, e.Message); }
                finally { installing = false; if (open.Enabled) EnableAudio(); }
                return;
            }
            if (original == null) return;
            string target = Separation.DefaultTarget(original);
            using (var dialog = new SaveFileDialog { Title = "Neuen Spurordner anlegen",
                FileName = Path.GetFileName(target), InitialDirectory = Path.GetDirectoryName(target),
                AddExtension = false, OverwritePrompt = false })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                target = dialog.FileName;
            }
            StopAudio();
            open.Enabled = save.Enabled = midi.Enabled = tracks.Enabled = poly.Enabled = false;
            play.Enabled = stop.Enabled = folder.Enabled = false;
            separate.Text = "Abbrechen";
            summary.Text = "Hybrid Demucs wird geladen ...";
            cancellation = new CancellationTokenSource();
            var progress = new Progress<int>(p => {
                if (cancellation != null && !cancellation.IsCancellationRequested)
                    summary.Text = "Instrumente werden getrennt ... " + p + " %";
            });
            string completed = null;
            try
            {
                completed = await Task.Run(() => Separation.Run(original, target, progress, cancellation.Token));
            }
            catch (OperationCanceledException) { summary.Text = "Trennung abgebrochen."; }
            catch (Exception e) { summary.Text = "Trennung fehlgeschlagen."; MessageBox.Show(this, e.Message); }
            finally
            {
                cancellation.Dispose();
                cancellation = null;
                open.Enabled = true;
                poly.Enabled = tracks.SelectedIndex != 3;
                save.Enabled = midi.Enabled = result != null && result.Notes.Count > 0;
                EnableAudio();
            }
            if (completed != null)
            {
                SetTracks(completed);
                tracks.SelectedIndex = 2;
            }
        }

        async void AnalyzeCurrent(string path)
        {
            if (!open.Enabled) return;
            StopAudio();
            bool multi = poly.Checked;
            open.Enabled = save.Enabled = midi.Enabled = poly.Enabled = false;
            tracks.Enabled = separate.Enabled = play.Enabled = stop.Enabled = folder.Enabled = false;
            grid.DataSource = null;
            result = null;
            source = path;
            Text = "WAV2SID65  ·  Stage 1c  ·  " + Path.GetFileName(path);
            summary.Text = "Tonhöhen werden analysiert ...";
            UseWaitCursor = true;
            try
            {
                if (tracks.SelectedIndex == 3)
                {
                    summary.Text = "Schlagzeug als WAV verfügbar. Die Tonhöhenerkennung ist für diese Spur deaktiviert.";
                    return;
                }
                result = await Task.Run(() => new Analysis(path, multi));
                grid.DataSource = result.Notes;
                summary.Text = result.Summary;
                save.Enabled = midi.Enabled = result.Notes.Count > 0;
            }
            catch (Exception e) { summary.Text = "Fehler beim Öffnen. " + e.Message; }
            finally
            {
                UseWaitCursor = false;
                open.Enabled = true;
                poly.Enabled = tracks.SelectedIndex != 3;
                EnableAudio();
            }
        }

        void Export(bool asMidi)
        {
            string ext = asMidi ? ".mid" : ".csv";
            using (var dialog = new SaveFileDialog {
                Filter = asMidi ? "MIDI-Datei (*.mid)|*.mid" : "CSV-Datei (*.csv)|*.csv",
                Title = asMidi ? "Neue MIDI-Datei anlegen" : "Neue CSV-Datei anlegen", OverwritePrompt = false,
                FileName = Path.GetFileNameWithoutExtension(source) + ".noten" + ext })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string path = dialog.FileName;
                if (!path.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) path += ext;
                try { result.Save(path); }
                catch (Exception e) { MessageBox.Show(this, e.Message, "Speichern fehlgeschlagen"); }
            }
        }
    }
}
