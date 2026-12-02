using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("StudySpace Native")]
[assembly: AssemblyDescription("StudySpace Windows desktop application")]
[assembly: AssemblyProduct("StudySpace")]
[assembly: AssemblyVersion("2.0.0.0")]

namespace StudySpace
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == "--test")
            {
                try { NativeTest.Run(args); return 0; }
                catch (Exception error)
                {
                    if (args.Length > 1) File.WriteAllText(args[1],error.ToString());
                    return 1;
                }
            }
            bool first;
            using (var session = new Mutex(true, @"LocalStudySpace.Native", out first))
            {
                if (!first)
                {
                    IntPtr window = NativeWindowTools.FindWindow(null, "StudySpace");
                    if (window != IntPtr.Zero)
                    {
                        NativeWindowTools.ShowWindow(window, 9);
                        NativeWindowTools.SetForegroundWindow(window);
                    }
                    return 0;
                }
                try
                {
                    string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudySpace", "Desktop");
                    using (var window = new MainWindow(new Store(path))) Application.Run(window);
                    return 0;
                }
                catch (Exception error)
                {
                    MessageBox.Show(error.Message, "StudySpace could not start", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
        }
    }
    internal static class NativeWindowTools
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        internal static extern IntPtr FindWindow(string className, string caption);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern bool ShowWindow(IntPtr handle, int command);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr handle);
    }
    internal static class Ui
    {
        internal static Color Bg = Color.FromArgb(245,244,237), Paper = Color.FromArgb(255,253,246), Ink = Color.FromArgb(39,55,44),
            Muted = Color.FromArgb(86,101,88), Edge = Color.FromArgb(221,222,209), Surface = Color.FromArgb(238,239,226);
        internal static readonly Color Forest = Color.FromArgb(37,55,44), Active = Color.FromArgb(65,86,66),
            Sage = Color.FromArgb(218,229,166), Inverse = Color.FromArgb(245,247,231);
        internal static readonly Font Body = new Font("Segoe UI",10), Small = new Font("Segoe UI",9), Bold = new Font("Segoe UI Semibold",10),
            Large = new Font("Georgia",30), Heading = new Font("Georgia",17), Mono = new Font("Consolas",11), Clock = new Font("Consolas",61);
        internal static void Theme(string mode)
        {
            Bg = Color.FromArgb(245,244,237); Paper = Color.FromArgb(255,253,246); Ink = Color.FromArgb(39,55,44);
            Muted = Color.FromArgb(86,101,88); Edge = Color.FromArgb(221,222,209); Surface = Color.FromArgb(238,239,226);
            if (mode == "sepia")
            {
                Bg = Color.FromArgb(239,227,202); Paper = Color.FromArgb(253,241,220); Edge = Color.FromArgb(210,198,169);
                Ink = Color.FromArgb(61,53,40); Muted = Color.FromArgb(95,80,65); Surface = Color.FromArgb(233,220,192);
            }
            if (mode == "dark")
            {
                Bg = Color.FromArgb(33,42,35); Paper = Color.FromArgb(44,55,46); Edge = Color.FromArgb(71,86,73);
                Ink = Inverse; Muted = Color.FromArgb(188,200,181); Surface = Color.FromArgb(54,68,57);
            }
        }
        internal static Label Label(string title, Font font = null, Color? color = null)
        {
            return new Label { Text = title, AutoSize = true, Font = font ?? Body, ForeColor = color ?? Ink,
                BackColor = Color.Transparent, Margin = new Padding(0,4,4,4), UseMnemonic = false };
        }
        internal static Button Button(string title, Action action, bool primary = false)
        {
            var b = new Button { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Height = 34,
                MinimumSize = new Size(36,34), Padding = new Padding(10,0,10,0), Cursor = Cursors.Hand, Font = Bold,
                Margin = new Padding(0,0,7,5), FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
                ForeColor = primary ? Forest : Ink, BackColor = primary ? Sage : Paper, UseMnemonic = false };
            b.FlatAppearance.BorderColor = primary ? Sage : Edge;
            b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(238,244,198) : Surface;
            if (action != null) b.Click += (s,e) => action();
            return b;
        }
        internal static FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Color.Transparent,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, Padding = Padding.Empty };
            row.Controls.AddRange(controls);
            return row;
        }
        internal static Panel Card(string title, Control content)
        {
            var p = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0,0,13,13), Padding = new Padding(17,13,17,16),
                BackColor = Paper, BorderStyle = BorderStyle.FixedSingle };
            var h = Label(title, Heading);
            h.Dock = DockStyle.Top;
            h.Padding = new Padding(0,0,0,10);
            content.Dock = DockStyle.Fill;
            p.Controls.Add(content); p.Controls.Add(h);
            return p;
        }
        internal static TableLayoutPanel Columns(int first = 50)
        {
            var table = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, BackColor = Color.Transparent,
                Margin = Padding.Empty, Padding = Padding.Empty };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,first));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100-first));
            table.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            return table;
        }
        internal static TextBox TextBox(string text = "", int width = 225)
        {
            return new TextBox { Text = text ?? "", Width = width, Font = Body, BackColor = Paper, ForeColor = Ink,
                Margin = new Padding(0,4,8,5), BorderStyle = BorderStyle.FixedSingle };
        }
        internal static NumericUpDown Number(decimal value, int min, int max, int width = 76, decimal step = 1)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, Increment = step, DecimalPlaces = step < 1 ? 1 : 0,
                Value = Math.Min(max,Math.Max(min,value)), Width = width, Font = Body, BackColor = Paper, ForeColor = Ink,
                Margin = new Padding(0,4,9,5) };
        }
        internal static ComboBox Select(string[] choices, int index = 0)
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Paper, ForeColor = Ink,
                Font = Body, Width = 155, Margin = new Padding(0,4,8,5) };
            box.Items.AddRange(choices);
            if (choices.Length > 0) box.SelectedIndex = Math.Min(index,choices.Length - 1);
            return box;
        }
        internal static ListBox List()
        {
            return new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Paper, ForeColor = Ink,
                Font = Body, IntegralHeight = false, ItemHeight = 22 };
        }
        internal static string Ask(IWin32Window owner, string title, string label, string value = "", bool multiline = false, bool secret = false)
        {
            using (var sheet = new Sheet(title))
            {
                var field = TextBox(value);
                field.Multiline = multiline;
                field.Height = multiline ? 124 : 26;
                field.UseSystemPasswordChar = secret;
                sheet.Field(label,field);
                sheet.Shown += (s,e) => { field.Focus(); if (!secret) field.SelectAll(); };
                return sheet.ShowDialog(owner) == DialogResult.OK ? field.Text.Trim() : null;
            }
        }
        internal static bool Confirm(IWin32Window owner, string question)
        {
            return MessageBox.Show(owner,question,"StudySpace",MessageBoxButtons.YesNo,MessageBoxIcon.Question) == DialogResult.Yes;
        }
    }
    internal sealed class Sheet : Form
    {
        private readonly Panel area;
        private int next = 12;
        internal Sheet(string title)
        {
            Text = title; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; BackColor = Ui.Paper; ForeColor = Ui.Ink;
            Font = Ui.Body; ClientSize = new Size(485,130);
            area = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16), BackColor = Ui.Paper, AutoScroll = true };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(10,4,10,0), BackColor = Ui.Surface };
            Button ok = Ui.Button("Save",null,true), cancel = Ui.Button("Cancel",null);
            ok.DialogResult = DialogResult.OK; cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.AddRange(new Control[] { ok,cancel });
            AcceptButton = ok; CancelButton = cancel;
            Controls.Add(area); Controls.Add(buttons);
        }
        internal void Field(string name, Control field)
        {
            var label = Ui.Label(name,Ui.Bold);
            label.Location = new Point(17,next);
            field.Location = new Point(17,next + 25);
            field.Width = ClientSize.Width - 35;
            field.AccessibleName = name;
            area.Controls.Add(label); area.Controls.Add(field);
            next += 35 + field.Height;
            ClientSize = new Size(ClientSize.Width,Math.Min(next + 47,Screen.PrimaryScreen.WorkingArea.Height-74));
        }
    }

    internal sealed partial class MainWindow : Form
    {
        private readonly Store store;
        private Workspace Data { get { return store.Data; } }
        private readonly Panel viewport, navigation;
        private readonly Label trail, status, audioName;
        private readonly Button audioToggle;
        private readonly Timer pulse = new Timer { Interval = 300 };
        private readonly Ambient ambient = new Ambient();
        private readonly System.Collections.Generic.Dictionary<string,Button> nav = new System.Collections.Generic.Dictionary<string,Button>();
        private Icon appIcon;
        private string view = "Overview", noteId;
        private DateTime plannerDay = DateTime.Today;
        private bool plannerWeek;
        private Label clock, clockStatus;
        private Button timerAction;
        private ReaderView reader;
        private long? sleepAt;
        private System.Windows.Forms.Timer saveDelay;

        internal MainWindow(Store source)
        {
            store = source;
            Ui.Theme(Data.settings.theme);
            Text = "StudySpace";
            appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Icon = appIcon;
            StartPosition = FormStartPosition.CenterScreen; Font = Ui.Body; KeyPreview = true;
            var workArea = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(1330,workArea.Width - 60),Math.Min(855,workArea.Height - 80));
            MinimumSize = new Size(765,565);
            BackColor = Ui.Bg; ForeColor = Ui.Ink;
            navigation = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Forest };
            var brand = new Panel { Dock = DockStyle.Top, Height = 96, Padding = new Padding(17,17,5,8), BackColor = Ui.Forest };
            var title = Ui.Label("StudySpace", new Font("Georgia",22), Ui.Inverse);
            title.Location = new Point(17,21); brand.Controls.Add(title);
            var subtitle = Ui.Label("PERSONAL WORKSPACE", Ui.Small, Ui.Sage);
            subtitle.Location = new Point(18,59); brand.Controls.Add(subtitle);
            var list = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Ui.Forest, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, AutoScroll = true, Padding = new Padding(12,7,4,0) };
            foreach (string key in new[] {"Overview","Focus Room","Library","Notes","Planner","Habit Tracker","Statistics","Settings"})
            {
                string route = key;
                var item = Ui.Button(key,() => ShowPage(route));
                item.AutoSize = false; item.Width = 175; item.Height = 40; item.TextAlign = ContentAlignment.MiddleLeft;
                item.FlatAppearance.BorderSize = 0; item.ForeColor = Ui.Inverse; item.BackColor = Ui.Forest;
                item.FlatAppearance.MouseOverBackColor = Ui.Active;
                list.Controls.Add(item); nav.Add(key,item);
            }
            var sound = new Panel { Dock = DockStyle.Bottom, Height = 110, Padding = new Padding(14), BackColor = Ui.Forest };
            var audioHeader = Ui.Label("AMBIENT AUDIO",Ui.Small,Ui.Sage);
            audioHeader.Location = new Point(14,11); sound.Controls.Add(audioHeader);
            audioName = Ui.Label("",Ui.Bold,Ui.Inverse); audioName.AutoSize = false;
            audioName.Location = new Point(14,32); audioName.Size = new Size(174,22); audioName.AutoEllipsis = true; sound.Controls.Add(audioName);
            audioToggle = Ui.Button("Play", ToggleAudio, true);
            var mixer = Ui.Button("Mixer", ShowMixer);
            audioToggle.Location = new Point(14,64); mixer.Location = new Point(88,64);
            sound.Controls.Add(audioToggle); sound.Controls.Add(mixer);
            navigation.Controls.Add(list); navigation.Controls.Add(brand); navigation.Controls.Add(sound);

            var workspace = new Panel { Dock = DockStyle.Fill };
            var bar = new Panel { Dock = DockStyle.Top, Height = 53, Padding = new Padding(19,0,19,0), BackColor = Ui.Surface };
            trail = Ui.Label("",Ui.Bold); trail.Location = new Point(20,17);
            var local = Ui.Label("●  Local workspace",Ui.Small,Ui.Muted);
            local.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            local.Location = new Point(18,17);
            bar.Controls.Add(trail); bar.Controls.Add(local);
            bar.Resize += (s,e) => local.Left = Math.Max(250,bar.ClientSize.Width - local.Width - 20);
            viewport = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Bg, Padding = new Padding(20,15,18,12) };
            status = Ui.Label("Ready",Ui.Small,Ui.Muted); status.Dock = DockStyle.Bottom; status.AutoSize = false;
            status.Padding = new Padding(19,3,6,0); status.Height = 28; status.BackColor = Ui.Surface;
            workspace.Controls.Add(viewport); workspace.Controls.Add(bar); workspace.Controls.Add(status);
            var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,205));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            shell.Controls.Add(navigation,0,0); shell.Controls.Add(workspace,1,0);
            Controls.Add(shell);
            saveDelay = new Timer { Interval = 500 };
            saveDelay.Tick += (s,e) => { saveDelay.Stop(); Save(); };
            pulse.Tick += (s,e) => TickWorkspace();
            pulse.Start();
            Shown += (s,e) => TickWorkspace();
            ShowPage("Overview"); RefreshAudio();
        }
        private void Save()
        {
            try { store.Save(); }
            catch (Exception error) { Report("Could not save: " + error.Message); }
        }
        private void SaveSoon() { saveDelay.Stop(); saveDelay.Start(); }
        internal void Report(string message) { status.Text = message; }
        private void ShowPage(string name)
        {
            if (saveDelay.Enabled) { saveDelay.Stop(); Save(); }
            if (reader != null) { reader.Dispose(); reader = null; }
            while (viewport.Controls.Count > 0) viewport.Controls[0].Dispose();
            clock = null; clockStatus = null; timerAction = null;
            view = name;
            viewport.BackColor = Ui.Bg;
            trail.Text = "Workspace  /  " + name;
            trail.ForeColor = Ui.Ink;
            trail.Parent.BackColor = Ui.Surface;
            status.BackColor = Ui.Surface; status.ForeColor = Ui.Muted;
            foreach (var item in nav) item.Value.BackColor = item.Key == name ? Ui.Active : Ui.Forest;
            switch (name)
            {
                case "Focus Room": BuildFocus(); break;
                case "Library": BuildLibrary(); break;
                case "Notes": BuildNotes(); break;
                case "Planner": BuildPlanner(); break;
                case "Habit Tracker": BuildJournal(); break;
                case "Statistics": BuildStats(); break;
                case "Settings": BuildSettings(); break;
                default: BuildOverview(); break;
            }
        }
        private void Place(string title, string description, Control contents)
        {
            var host = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Bg };
            var head = new Panel { Height = 92, Dock = DockStyle.Top, BackColor = Ui.Bg };
            var h = Ui.Label(title,Ui.Large);
            h.Location = new Point(0,2);
            head.Controls.Add(h);
            if (!String.IsNullOrEmpty(description))
            {
                var sub = Ui.Label(description,Ui.Body,Ui.Muted);
                sub.Location = new Point(2,59); head.Controls.Add(sub);
            }
            contents.Dock = DockStyle.Fill;
            host.Controls.Add(contents); host.Controls.Add(head);
            viewport.Controls.Add(host);
        }
        private Note NewNote()
        {
            var note = new Note();
            Data.notes.Add(note); noteId = note.id; Save();
            return note;
        }
        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            if (keys == (Keys.Control | Keys.N)) { NewNote(); ShowPage("Notes"); return true; }
            if (keys == (Keys.Control | Keys.O)) { ImportBooks(); return true; }
            if (keys == (Keys.Alt | Keys.F)) { ShowPage("Focus Room"); return true; }
            return base.ProcessCmdKey(ref message,keys);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            pulse.Stop(); saveDelay.Stop();
            if (reader != null) { reader.Dispose(); reader = null; }
            ambient.Dispose(); Save();
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                pulse.Dispose();
                if (saveDelay != null) saveDelay.Dispose();
                if (appIcon != null) appIcon.Dispose();
            }
            base.Dispose(disposing);
        }

        private void BuildOverview()
        {
            DateTime now = DateTime.Now;
            string greeting = now.Hour < 12 ? "Good morning." : now.Hour < 18 ? "Good afternoon." : "Good evening.";
            var today = Data.tasks.Where(t => t.date == Store.Today).OrderBy(t => t.done).ThenBy(t => t.time).ToList();
            var next = today.FirstOrDefault(t => !t.done);
            var book = Data.docs.Where(b => b.last > 0).OrderByDescending(b => b.last).FirstOrDefault();
            int minutes = Data.sessions.Where(s => s.date == Store.Today).Sum(s => s.minutes);
            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = Padding.Empty };
            outer.RowStyles.Add(new RowStyle(SizeType.Percent,56)); outer.RowStyles.Add(new RowStyle(SizeType.Percent,44));
            var top = Ui.Columns(66); var bottom = Ui.Columns();
            var hero = new Hero();
            hero.Controls.Add(At(Ui.Label("FOCUS ROOM",Ui.Small,Ui.Sage),24,22));
            var heroTitle = Ui.Label(next == null ? "Space to focus." : next.title,Ui.Large,Ui.Inverse);
            heroTitle.AutoSize = false; heroTitle.Height = 102; heroTitle.Width = 460;
            heroTitle.AutoEllipsis = true; hero.Controls.Add(At(heroTitle,22,46));
            var heroHint = Ui.Label("Give one task your full attention.",Ui.Body,Ui.Inverse);
            hero.Controls.Add(At(heroHint,26,117));
            var start = Ui.Button("Start session",() => {
                if (!Data.timer.until.HasValue) { AttachTask(next); ActivateTimer(); }
                ShowPage("Focus Room");
            },true);
            var sanctuary = Ui.Button("Sanctuary",ShowSanctuary);
            hero.Controls.Add(At(start,25,165)); hero.Controls.Add(At(sanctuary,158,165));
            hero.Resize += (s,e) => heroTitle.Width = Math.Max(200,hero.ClientSize.Width - 40);
            top.Controls.Add(hero,0,0);
            var goal = new Panel { BackColor = Ui.Paper };
            var amount = Ui.Label(minutes + " / " + Data.settings.goal + " min",Ui.Large);
            var bar = new ProgressBar { Height = 9, Maximum = Data.settings.goal, Value = Math.Min(minutes,Data.settings.goal), Width = 210 };
            goal.Controls.Add(At(amount,0,7)); goal.Controls.Add(At(bar,0,67));
            goal.Controls.Add(At(Ui.Button("View statistics",() => ShowPage("Statistics")),0,96));
            goal.Resize += (s,e) => bar.Width = Math.Max(40,goal.ClientSize.Width - 7);
            top.Controls.Add(Ui.Card("Today’s focus",goal),1,0);
            var read = new Panel { BackColor = Ui.Paper };
            read.Controls.Add(At(Ui.Label(book == null ? "Add a PDF or EPUB to begin." : book.title,Ui.Bold),0,12));
            read.Controls.Add(At(Ui.Button(book == null ? "Import a book" : "Continue reading",
                () => { if (book == null) ImportBooks(); else OpenBook(book); },true),0,52));
            read.Controls.Add(At(Ui.Button("Library",() => ShowPage("Library")),0,94));
            bottom.Controls.Add(Ui.Card("Continue reading",read),0,0);
            var tasks = new Panel { BackColor = Ui.Paper };
            tasks.Controls.Add(At(Ui.Label(today.Count == 0 ? "Nothing scheduled yet." : today.Count(t => t.done) + " / " + today.Count + " tasks complete",Ui.Bold),0,12));
            tasks.Controls.Add(At(Ui.Button("Open planner",() => ShowPage("Planner"),true),0,52));
            tasks.Controls.Add(At(Ui.Button("Quick note",() => { NewNote(); ShowPage("Notes"); }),0,94));
            bottom.Controls.Add(Ui.Card("Today’s plan",tasks),1,0);
            outer.Controls.Add(top,0,0); outer.Controls.Add(bottom,0,1);
            Place(greeting,now.ToString("dddd, MMMM d, yyyy",CultureInfo.GetCultureInfo("en-US")),outer);
        }
        private static T At<T>(T control,int x,int y) where T : Control { control.Location = new Point(x,y); return control; }

        private sealed class Hero : Panel
        {
            private readonly Image art;
            private readonly Stream imageSource;
            internal Hero()
            {
                Dock = DockStyle.Fill; Margin = new Padding(0,0,13,13); BackColor = Ui.Forest; DoubleBuffered = true;
                imageSource = Assembly.GetExecutingAssembly().GetManifestResourceStream("StudySpace.Botanical");
                if (imageSource != null) art = Image.FromStream(imageSource);
            }
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                if (Width < 1 || Height < 1) return;
                using (var brush = new LinearGradientBrush(ClientRectangle,Ui.Forest,Ui.Active,15))
                    e.Graphics.FillRectangle(brush,ClientRectangle);
                if (art != null)
                {
                    int width = Math.Min(Width * 3 / 4, (int)(Height * 1.6));
                    e.Graphics.DrawImage(art,new Rectangle(Width-width,0,width,Height));
                }
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing) { if (art != null) art.Dispose(); if (imageSource != null) imageSource.Dispose(); }
                base.Dispose(disposing);
            }
        }
    }
}
