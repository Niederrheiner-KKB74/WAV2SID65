using System;
using System.Drawing;
using System.IO;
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
            Text = "WAV2SID65  ·  Stage 1b";
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            ForeColor = Ink;
            BackColor = Color.FromArgb(241, 245, 249);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(960, 550);
            MinimumSize = new Size(840, 380);
            Padding = new Padding(20);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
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
            layout.Controls.Add(summary, 0, 1);
            SetupTable();
            layout.Controls.Add(grid, 0, 2);
            layout.Controls.Add(new Label { AutoSize = true, Padding = new Padding(0, 10, 0, 0),
                Text = "A4 = 440 Hz    ·    B entspricht dem deutschen H    ·    Zeiten in Sekunden    ·    Bis zu sechs Töne gleichzeitig" }, 0, 3);
            Controls.Add(layout);

            save.Enabled = midi.Enabled = false;
            poly.CheckedChanged += delegate {
                UpdateMode();
                if (source != null) Analyze(source);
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

        async void Analyze(string path)
        {
            if (!open.Enabled) return;
            bool multi = poly.Checked;
            open.Enabled = save.Enabled = midi.Enabled = poly.Enabled = false;
            grid.DataSource = null;
            result = null;
            source = path;
            Text = "WAV2SID65  ·  Stage 1b  ·  " + Path.GetFileName(path);
            summary.Text = "Tonhöhen werden analysiert ...";
            UseWaitCursor = true;
            try
            {
                result = await Task.Run(() => new Analysis(path, multi));
                grid.DataSource = result.Notes;
                summary.Text = result.Summary;
                save.Enabled = midi.Enabled = result.Notes.Count > 0;
            }
            catch (Exception e) { summary.Text = "Fehler beim Öffnen. " + e.Message; }
            finally { UseWaitCursor = false; open.Enabled = poly.Enabled = true; }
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
