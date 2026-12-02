using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows.Forms;

namespace StudySpace
{
    internal sealed class Ambient : IDisposable
    {
        internal static readonly string[] Keys = {"rain","brown","white","pink","ocean","wind","fire","forest","storm","library"};
        internal static readonly string[] Names = {"Soft Rain","Brown Noise","White Noise","Pink Noise","Ocean Waves","Wind",
            "Fireplace","Forest","Thunderstorm","Quiet Library"};
        private SoundPlayer player;
        private MemoryStream stream;
        internal bool Playing { get; private set; }
        internal void Play(AudioData audio)
        {
            Stop();
            if (audio.mix.Count == 0) return;
            Playing = true;
            if (audio.muted || audio.volume == 0) return;
            stream = BuildWave(audio);
            player = new SoundPlayer(stream);
            try { player.PlayLooping(); }
            catch { Stop(); throw; }
        }
        internal void Stop()
        {
            if (player != null) { player.Stop(); player.Dispose(); player = null; }
            if (stream != null) { stream.Dispose(); stream = null; }
            Playing = false;
        }
        internal static MemoryStream BuildWave(AudioData audio)
        {
            const int rate = 22050, frames = rate * 7;
            var selected = Keys.Where(k => audio.mix.ContainsKey(k)).ToArray();
            var mix = new float[frames];
            var rng = new Random(58746);
            foreach (string key in selected)
            {
                double low = 0, smooth = 0, pink = 0, crack = 0, level = Math.Max(0,Math.Min(100,audio.mix[key])) / 100.0;
                for (int i = 0; i < frames; i++)
                {
                    double w = rng.NextDouble()*2-1, t = i/(double)rate, phase = i*2*Math.PI/frames;
                    low = .972*low + .028*w; smooth = .86*smooth + .14*w; pink = .985*pink + .075*w;
                    if (rng.NextDouble() < .0017) crack = (rng.NextDouble()-.5)*.7;
                    crack *= .96;
                    double signal;
                    switch (key)
                    {
                        case "white": signal = w*.34; break;
                        case "pink": signal = (pink + smooth + .14*w)*.45; break;
                        case "brown": signal = 2.1*low; break;
                        case "ocean": signal = (smooth*1.5 + .07*w) * (.55+.40*Math.Cos(phase)); break;
                        case "wind": signal = low * (1.0 + .62*Math.Sin(phase)); break;
                        case "fire": signal = .65*low + crack + .025*w; break;
                        case "forest": signal = .44*smooth + .15*Math.Pow(Math.Max(0,Math.Sin(phase*4)),27)*Math.Sin(t*10100+10*Math.Sin(t*36)); break;
                        case "storm": signal = .10*w + (1.1 + 1.7*Math.Pow(Math.Max(0,Math.Cos(phase)),6))*low; break;
                        case "library": signal = .65*low + .09*smooth; break;
                        default: signal = .16*w + .5*smooth; break;
                    }
                    mix[i] += (float)(level * signal);
                }
            }
            double gain = .80 * Math.Max(0,Math.Min(100,audio.volume)) / Math.Sqrt(Math.Max(1,selected.Length)) / 100;
            var file = new MemoryStream();
            var writer = new BinaryWriter(file);
            writer.Write(new[] {'R','I','F','F'}); writer.Write(36+frames*2); writer.Write(new[] {'W','A','V','E'});
            writer.Write(new[] {'f','m','t',' '}); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(rate); writer.Write(rate*2); writer.Write((short)2); writer.Write((short)16);
            writer.Write(new[] {'d','a','t','a'}); writer.Write(frames*2);
            for (int i = 0; i < frames; i++)
                writer.Write((short)(Math.Max(-1,Math.Min(1,mix[i]*gain)) * Math.Min(1,Math.Min(i,frames-i-1)/320.0)*32760));
            writer.Flush(); file.Position = 0; return file;
        }
        public void Dispose() { Stop(); }
    }

    internal sealed partial class MainWindow
    {
        private int statsDays = 7;
        private int SecondsLeft
        {
            get { return Data.timer.until.HasValue ? Math.Max(0,(int)Math.Min(10800,Math.Ceiling((Data.timer.until.Value - Store.Now)/1000.0))) : Math.Max(0,Data.timer.remaining); }
        }
        private int MinutesFor(string mode)
        {
            return mode == "short" ? Data.settings.@short : mode == "long" ? Data.settings.@long : Data.settings.focus;
        }
        private static string ModeName(string mode) { return mode == "short" ? "Short break" : mode == "long" ? "Long break" : "Focus"; }
        private string TimeText { get { int seconds=SecondsLeft; return (seconds/60).ToString("00")+":"+(seconds%60).ToString("00"); } }
        private string TimerActionText
        {
            get
            {
                return Data.timer.until.HasValue ? "Pause" : Data.timer.remaining < MinutesFor(Data.timer.mode)*60 ? "Resume" :
                    Data.timer.mode == "focus" ? "Start focus" : "Start break";
            }
        }
        private void AttachTask(StudyTask task)
        {
            if (Data.timer.until.HasValue || Data.timer.remaining != MinutesFor(Data.timer.mode)*60)
            {
                Report("Reset the current timer to change its task.");
                return;
            }
            Data.timer.task = task == null ? null : task.id;
            SetMode("focus");
        }
        private void SetMode(string mode)
        {
            Data.timer.mode = mode;
            Data.timer.until = null;
            Data.timer.planned = MinutesFor(mode);
            Data.timer.remaining = Data.timer.planned*60;
            Save(); UpdateClock();
        }
        private void ActivateTimer()
        {
            TickWorkspace();
            if (Data.timer.until.HasValue)
            {
                Data.timer.remaining = SecondsLeft;
                Data.timer.until = null;
            }
            else
            {
                if (Data.timer.remaining <= 0) Data.timer.remaining = MinutesFor(Data.timer.mode)*60;
                if (Data.timer.remaining == MinutesFor(Data.timer.mode)*60) Data.timer.planned = MinutesFor(Data.timer.mode);
                Data.timer.until = Store.Now + Data.timer.remaining*1000L;
            }
            Save(); UpdateClock();
        }
        private void TickWorkspace()
        {
            if (Data.timer.until.HasValue && SecondsLeft == 0)
            {
                long end = Data.timer.until.Value;
                string mode = Data.timer.mode;
                if (mode == "focus")
                {
                    var task = Data.tasks.FirstOrDefault(t => t.id == Data.timer.task);
                    Data.sessions.Add(new FocusRecord { at = end, date = Store.Day(DateTimeOffset.FromUnixTimeMilliseconds(end).LocalDateTime),
                        minutes = Data.timer.planned > 0 ? Data.timer.planned : Data.settings.focus, task = Data.timer.task,
                        title = task == null ? "" : task.title });
                    Data.timer.round++;
                }
                SetMode(mode == "focus" ? (Data.timer.round % Data.settings.every == 0 ? "long" : "short") : "focus");
                if (Data.settings.chime) SystemSounds.Asterisk.Play();
                Report(mode == "focus" ? "Focus complete. Time for a break." : "Break complete.");
                if (WindowState != FormWindowState.Minimized && (view == "Overview" || view == "Focus Room" || view == "Statistics")) ShowPage(view);
            }
            if (sleepAt.HasValue && Store.Now >= sleepAt.Value)
            {
                sleepAt = null; ambient.Stop(); RefreshAudio(); Report("Ambient sleep timer ended.");
            }
            if (reader != null) reader.CountReadingTime();
            UpdateClock();
        }
        private void UpdateClock()
        {
            if (clock != null) clock.Text = TimeText;
            if (timerAction != null) timerAction.Text = TimerActionText;
            if (clockStatus != null)
            {
                var task = Data.tasks.FirstOrDefault(t => t.id == Data.timer.task);
                clockStatus.Text = ModeName(Data.timer.mode) + (task == null ? "" : "  /  " + task.title);
            }
        }
        private void BuildFocus()
        {
            var table = Ui.Columns(63);
            var left = new Panel { BackColor = Ui.Paper, Padding = new Padding(20), Dock = DockStyle.Fill, Margin = new Padding(0,0,13,0) };
            var modes = Ui.Row(Ui.Button("Focus",() => SetMode("focus"),Data.timer.mode=="focus"),
                Ui.Button("Short break",() => SetMode("short"),Data.timer.mode=="short"),
                Ui.Button("Long break",() => SetMode("long"),Data.timer.mode=="long"));
            left.Controls.Add(modes);
            clock = Ui.Label(TimeText,Ui.Clock); clock.AutoSize = false; clock.TextAlign = ContentAlignment.MiddleCenter;
            clockStatus = Ui.Label("",Ui.Bold,Ui.Muted); clockStatus.AutoSize = false;
            clockStatus.TextAlign = ContentAlignment.MiddleCenter;
            timerAction = Ui.Button(TimerActionText,ActivateTimer,true);
            var buttons = Ui.Row(timerAction,Ui.Button("Reset",() => { Data.timer.task = null; SetMode(Data.timer.mode); }),
                Ui.Button("Sanctuary",ShowSanctuary), Ui.Button("Settings",EditTimer));
            buttons.Dock = DockStyle.None;
            left.Controls.Add(clockStatus); left.Controls.Add(clock); left.Controls.Add(buttons);
            EventHandler layout = (s,e) => {
                int middle = Math.Max(190,left.ClientSize.Height/2);
                clockStatus.SetBounds(8,middle-86,left.ClientSize.Width-16,30);
                clock.SetBounds(5,middle-54,left.ClientSize.Width-10,106);
                buttons.SetBounds(Math.Max(12,(left.ClientSize.Width-376)/2),middle+83,Math.Min(410,left.ClientSize.Width-19),72);
            };
            left.Resize += layout; layout(null,EventArgs.Empty);
            table.Controls.Add(left,0,0);
            var history = Ui.List();
            int done = Data.sessions.Where(s => s.date == Store.Today).Sum(s => s.minutes);
            history.Items.Add(done + " / " + Data.settings.goal + " min today");
            foreach (FocusRecord record in Data.sessions.AsEnumerable().Reverse().Take(30))
                history.Items.Add(record.date + "   " + record.minutes + " min   " + record.title);
            table.Controls.Add(Ui.Card("Focus history",history),1,0);
            Place("Focus Room","Set aside time for one task and take a break when it ends.",table);
            UpdateClock();
        }
        private void EditTimer()
        {
            using (var sheet = new Sheet("Timer settings"))
            {
                var focus = Ui.Number(Data.settings.focus,1,180);
                var shortBreak = Ui.Number(Data.settings.@short,1,60);
                var longBreak = Ui.Number(Data.settings.@long,1,120);
                var every = Ui.Number(Data.settings.every,1,12);
                var goal = Ui.Number(Data.settings.goal,1,1440);
                var chime = new CheckBox { Text = "Play a chime", Checked = Data.settings.chime, Height = 27 };
                var preset = Ui.Select(new[]{"Custom","25 / 5","50 / 10"});
                preset.SelectedIndexChanged += (s,e) => {
                    if (preset.SelectedIndex > 0) { focus.Value = preset.SelectedIndex == 1 ? 25 : 50; shortBreak.Value = preset.SelectedIndex == 1 ? 5 : 10; }
                };
                sheet.Field("Preset",preset); sheet.Field("Focus minutes",focus); sheet.Field("Short break",shortBreak);
                sheet.Field("Long break",longBreak); sheet.Field("Cycles before long break",every); sheet.Field("Daily target (minutes)",goal);
                sheet.Field("Reminders",chime);
                if (sheet.ShowDialog(this) != DialogResult.OK) return;
                var prefs = Data.settings;
                bool ready = !Data.timer.until.HasValue && Data.timer.remaining == MinutesFor(Data.timer.mode)*60;
                prefs.focus = (int)focus.Value; prefs.@short = (int)shortBreak.Value; prefs.@long = (int)longBreak.Value;
                prefs.every = (int)every.Value; prefs.goal = (int)goal.Value; prefs.chime = chime.Checked;
                if (ready) SetMode(Data.timer.mode);
                Save(); ShowPage(view);
            }
        }
        private void ShowSanctuary()
        {
            using (var space = new Form { Text = "StudySpace — Sanctuary", FormBorderStyle = FormBorderStyle.None,
                WindowState = FormWindowState.Maximized, ShowInTaskbar = false, BackColor = Ui.Forest, KeyPreview = true })
            using (var update = new Timer { Interval = 250 })
            {
                var banner = new Label { Text = "SANCTUARY", Dock = DockStyle.Top, Height = 100, ForeColor = Ui.Sage,
                    TextAlign = ContentAlignment.BottomCenter, Font = Ui.Mono };
                var time = new Label { Dock = DockStyle.Fill, ForeColor = Ui.Inverse, TextAlign = ContentAlignment.MiddleCenter, Font = Ui.Clock, Text = TimeText };
                var bar = Ui.Row(); bar.Dock = DockStyle.Bottom; bar.AutoSize = false; bar.Height = 125;
                var start = Ui.Button(TimerActionText,ActivateTimer,true);
                var close = Ui.Button("Exit sanctuary",() => space.Close());
                bar.Controls.Add(start); bar.Controls.Add(close);
                bar.Resize += (s,e) => bar.Padding = new Padding(Math.Max(12,bar.Width/2-100),0,0,0);
                space.Controls.Add(time); space.Controls.Add(banner); space.Controls.Add(bar);
                space.KeyDown += (s,e) => { if (e.KeyCode == Keys.Escape) space.Close(); };
                update.Tick += (s,e) => { time.Text = TimeText; start.Text = TimerActionText; };
                update.Start(); space.ShowDialog(this);
            }
        }
        private void RefreshAudio()
        {
            Playlist list = Data.audio.playlists.FirstOrDefault(p => p.id == Data.audio.playlist);
            audioName.Text = list == null ? (Data.audio.mix.Count == 0 ? "Silence" : "Custom mix") : list.title;
            audioToggle.Text = ambient.Playing ? "Pause" : "Play";
        }
        private void ToggleAudio()
        {
            try { if (ambient.Playing) ambient.Stop(); else ambient.Play(Data.audio); }
            catch (Exception error) { Report("Audio could not start: " + error.Message); }
            RefreshAudio();
        }
        private void ShowMixer()
        {
            using (var sheet = new Sheet("Ambient mixer"))
            {
                var list = Ui.Select(Data.audio.playlists.Select(p => p.title).Concat(new[]{"Custom mix"}).ToArray(),
                    Math.Max(0,Data.audio.playlists.FindIndex(p => p.id == Data.audio.playlist)));
                if (Data.audio.playlist == null) list.SelectedIndex = list.Items.Count - 1;
                var panel = new TableLayoutPanel { Height = 279, ColumnCount = 2, RowCount = 5, BackColor = Ui.Paper };
                panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50)); panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
                var switches = new Dictionary<string,CheckBox>(); var gains = new Dictionary<string,NumericUpDown>();
                for (int i = 0; i < Ambient.Keys.Length; i++)
                {
                    string key = Ambient.Keys[i]; int value;
                    bool on = Data.audio.mix.TryGetValue(key,out value);
                    var check = new CheckBox { Text = Ambient.Names[i], Checked = on, Width = 117, Height = 30, Margin = Padding.Empty };
                    var gain = Ui.Number(on ? value : 45,0,100,62);
                    switches.Add(key,check); gains.Add(key,gain);
                    var row = Ui.Row(check,gain); row.Dock = DockStyle.Fill; panel.Controls.Add(row,i%2,i/2);
                    panel.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
                }
                var volume = Ui.Number(Data.audio.volume,0,100); var sleep = Ui.Number(0,0,720);
                var mute = new CheckBox { Text = "Mute audio", Checked = Data.audio.muted, Height = 27 };
                var newName = Ui.TextBox(); newName.MaxLength = 55;
                Action<Playlist> apply = preset => {
                    foreach (string key in Ambient.Keys)
                    {
                        int gain;
                        bool on = preset.mix.TryGetValue(key,out gain);
                        switches[key].Checked = on;
                        if (on) gains[key].Value = Math.Min(100,Math.Max(0,gain));
                    }
                };
                list.SelectedIndexChanged += (s,e) => { if (list.SelectedIndex >= 0 && list.SelectedIndex < Data.audio.playlists.Count) apply(Data.audio.playlists[list.SelectedIndex]); };
                sheet.Field("Playlist",list); sheet.Field("Select sounds and per-sound volume (0–100)",panel);
                sheet.Field("Master volume (0–100)",volume); sheet.Field("Mute",mute);
                sheet.Field("Sleep timer in minutes (0 turns it off)",sleep);
                sheet.Field("Save current mix as new playlist (optional)",newName);
                if (sheet.ShowDialog(this) != DialogResult.OK) return;
                var mix = Ambient.Keys.Where(k => switches[k].Checked).ToDictionary(k => k,k => (int)gains[k].Value);
                string saved = newName.Text.Trim();
                Playlist chosen = list.SelectedIndex < Data.audio.playlists.Count ? Data.audio.playlists[list.SelectedIndex] : null;
                if (saved.Length > 0)
                {
                    chosen = new Playlist { id = Store.Id(), title = saved, mix = new Dictionary<string,int>(mix) };
                    Data.audio.playlists.Add(chosen);
                }
                else if (chosen != null && (chosen.mix.Count != mix.Count || mix.Any(pair => !chosen.mix.ContainsKey(pair.Key) || chosen.mix[pair.Key] != pair.Value))) chosen = null;
                Data.audio.mix = mix; Data.audio.volume = (int)volume.Value; Data.audio.muted = mute.Checked;
                Data.audio.playlist = chosen == null ? null : chosen.id;
                sleepAt = sleep.Value > 0 ? Store.Now + (long)sleep.Value*60000 : (long?)null;
                if (ambient.Playing)
                    try { ambient.Play(Data.audio); } catch (Exception error) { Report("Audio could not start: " + error.Message); }
                Save(); RefreshAudio();
            }
        }
        private void BuildStats()
        {
            var host = new Panel { BackColor = Ui.Bg };
            var recent = Enumerable.Range(0,statsDays).Select(n => Store.Day(DateTime.Today.AddDays(n-statsDays+1))).ToArray();
            var focus = recent.Select(day => Data.sessions.Where(s => s.date == day).Sum(s => s.minutes)).ToArray();
            var read = Data.reading.Where(s => recent.Contains(s.date)).ToArray();
            var sessions = Data.sessions.Where(s => recent.Contains(s.date)).ToArray();
            var toolbar = Ui.Row(Ui.Button("Week",() => { statsDays = 7; ShowPage(view); },statsDays==7),
                Ui.Button("Month",() => { statsDays = 30; ShowPage(view); },statsDays==30));
            var summary = Ui.Label(focus.Sum() + " min focused  ·  " + sessions.Length + " sessions  ·  " +
                (read.Sum(r => r.seconds)/60) + " min reading  ·  " + read.Sum(r => r.pages.Count) + " pages or chapters",Ui.Bold);
            summary.Dock = DockStyle.Top; summary.Padding = new Padding(0,9,0,13);
            var table = Ui.Columns(58);
            table.Controls.Add(Ui.Card("Focus by day",new FocusChart(focus)),0,0);
            var details = Ui.List();
            details.Items.Add(Data.docs.Count(b => b.progress == 100) + " books completed");
            details.Items.Add(focus.Count(n => n > 0) + " days with focus sessions");
            if (focus.Max() > 0) details.Items.Add("Most focus: " + recent[Array.IndexOf(focus,focus.Max())] + " (" + focus.Max() + " min)");
            foreach (var group in sessions.GroupBy(s => {
                var task = Data.tasks.FirstOrDefault(t => t.id == s.task);
                return task == null || String.IsNullOrWhiteSpace(task.subject) ? "General focus" : task.subject;
            })) details.Items.Add(group.Key + " · " + group.Sum(x => x.minutes) + " min");
            table.Controls.Add(Ui.Card("Study activity",details),1,0);
            host.Controls.Add(table); host.Controls.Add(summary); host.Controls.Add(toolbar);
            Place("Statistics","Review your focus sessions and reading progress.",host);
        }
        private sealed class FocusChart : Control
        {
            private readonly int[] values;
            internal FocusChart(int[] data) { values = data; BackColor = Ui.Paper; DoubleBuffered = true; }
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Width < 50 || Height < 50) return;
                int maximum = Math.Max(10,values.Max());
                float bottom = ClientSize.Height - 34, top = 22, step = (ClientSize.Width - 42f) / values.Length;
                using (var brush = new SolidBrush(Ui.Active))
                using (var line = new Pen(Ui.Edge))
                using (var text = new SolidBrush(Ui.Muted))
                {
                    for (int i = 0; i <= 4; i++)
                    {
                        float y = top + (bottom-top)*i/4;
                        e.Graphics.DrawLine(line,30,y,Width-6,y);
                        e.Graphics.DrawString((maximum*(4-i)/4).ToString(),Ui.Small,text,0,y-7);
                    }
                    for (int i = 0; i < values.Length; i++)
                    {
                        float height = Math.Max(2,(bottom-top)*values[i]/maximum);
                        e.Graphics.FillRectangle(brush,34+i*step,bottom-height,Math.Max(2,step*.58f),height);
                        if (values.Length <= 7 || i%5 == 0)
                            e.Graphics.DrawString(DateTime.Today.AddDays(i-values.Length+1).ToString(values.Length <= 7 ? "ddd" : "d"),Ui.Small,text,29+i*step,bottom+5);
                    }
                }
            }
        }
    }
}
