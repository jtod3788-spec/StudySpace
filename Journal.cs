using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace StudySpace
{
    internal sealed partial class MainWindow
    {
        private static readonly string[] Moods = {"No entry","Sad","Tired","Neutral","Happy","Very happy"};
        private static string Pct(int done, int slots) { return (slots > 0 ? Math.Round(done*100.0/slots,1) : 0).ToString("0.#") + "%"; }
        private void BuildJournal()
        {
            Journal journal = Data.tracker;
            JournalMonth month = journal.Current();
            var host = new Panel { BackColor = Ui.Bg };
            var picker = new DateTimePicker { CustomFormat = "MMMM yyyy", Format = DateTimePickerFormat.Custom, Width = 160,
                Value = Store.Date(journal.active+"-01"), ShowUpDown = true, Margin = new Padding(0,4,9,5) };
            picker.ValueChanged += (s,e) => { journal.active=Store.Month(picker.Value); Save(); ShowPage("Habit Tracker"); };
            var g = new JournalGrid(month);
            var title = Ui.Label(month.title,Ui.Heading); title.Dock = DockStyle.Top;
            var summary = Ui.Label("",Ui.Body,Ui.Muted); summary.Dock = DockStyle.Top; summary.Padding = new Padding(0,6,0,9);
            Action refresh = () => {
                int done = month.habits.Sum(h => h.marks.Count(m => m == 1));
                var sleep = month.sleep.Where(x => x.HasValue).Select(x => x.Value).ToArray();
                summary.Text = (String.IsNullOrWhiteSpace(month.label) ? picker.Value.ToString("MMMM yyyy") : month.label) + "  ·  " +
                    done + " habits completed  ·  " + Pct(done,month.habits.Count*30) + " of all slots  ·  " +
                    (sleep.Length > 0 ? sleep.Average().ToString("0.0")+" h average sleep" : "no sleep recorded");
                g.Invalidate(); Save();
            };
            refresh();
            Action<bool> habitEditor = edit => {
                if (edit && (g.CurrentRow == null || g.CurrentRow.Index >= month.habits.Count)) return;
                Habit h = edit ? month.habits[g.CurrentRow.Index] : new Habit();
                string value = Ui.Ask(this,edit ? "Edit habit" : "Add habit","Habit name",h.title);
                if (!String.IsNullOrWhiteSpace(value))
                {
                    h.title=value; if (!edit) month.habits.Add(h);
                    Save(); ShowPage("Habit Tracker");
                }
            };
            var actions = Ui.Row(picker,Ui.Button("Add habit",() => habitEditor(false),true),Ui.Button("Edit habit",() => habitEditor(true)),
                Ui.Button("Delete habit",() => {
                    if (g.CurrentRow != null && g.CurrentRow.Index < month.habits.Count && Ui.Confirm(this,"Delete this habit and all its entries?"))
                    { month.habits.RemoveAt(g.CurrentRow.Index); Save(); ShowPage("Habit Tracker"); }
                }),Ui.Button("Edit heading",() => {
                    using (var edit = new Sheet("Journal heading"))
                    {
                        var name = Ui.TextBox(month.title); var label = Ui.TextBox(month.label);
                        edit.Field("Title",name); edit.Field("Custom month label (optional)",label);
                        if (edit.ShowDialog(this) == DialogResult.OK && !String.IsNullOrWhiteSpace(name.Text))
                        { month.title = name.Text.Trim(); month.label = label.Text.Trim(); Save(); ShowPage("Habit Tracker"); }
                    }
                }));
            var commands = Ui.Row(Ui.Button("Export JSON",ExportJournal),Ui.Button("Import JSON",ImportJournal),
                Ui.Button("Reset entries",() => {
                    if (!Ui.Confirm(this,"Clear all habit marks, sleep logs, and mood ratings for this month?")) return;
                    foreach (Habit h in month.habits) Array.Clear(h.marks,0,30);
                    Array.Clear(month.sleep,0,30); Array.Clear(month.mood,0,30);
                    g.Sync(); refresh();
                }));
            g.CellClick += (s,e) => {
                if (e.RowIndex < 0 || e.ColumnIndex < 1 || e.ColumnIndex > 30) return;
                int day = e.ColumnIndex - 1;
                if (e.RowIndex < month.habits.Count)
                {
                    Habit h = month.habits[e.RowIndex];
                    int mark = ((h.marks[day] ?? 0) + 1) % 3;
                    h.marks[day] = mark == 0 ? (int?)null : mark;
                }
                else if (!LogWellness(month,e.RowIndex == month.habits.Count,day)) return;
                g.Sync(); refresh();
            };
            g.KeyDown += (s,e) => {
                if (e.KeyCode != Keys.Space || g.CurrentCell == null || g.CurrentCell.ColumnIndex < 1 || g.CurrentCell.ColumnIndex > 30) return;
                g.ApplyAtCurrent(); e.Handled = true; e.SuppressKeyPress = true;
            };
            g.CellDoubleClick += (s,e) => { if (e.ColumnIndex == 0 && e.RowIndex >= 0 && e.RowIndex < month.habits.Count) habitEditor(true); };
            host.Controls.Add(g); host.Controls.Add(summary); host.Controls.Add(title); host.Controls.Add(commands); host.Controls.Add(actions);
            Place("Habit Tracker","Mark habits and click the Sleep or Mood chart to log a day.",host);
        }
        private bool LogWellness(JournalMonth month,bool isSleep,int day)
        {
            using (var sheet = new Sheet((isSleep ? "Sleep" : "Mood") + " · Day " + (day+1)))
            {
                if (isSleep)
                {
                    var minutes = Ui.Number((decimal)(month.sleep[day] ?? 0),0,10,70,.5m);
                    var clear = new CheckBox { Text = "Clear this day", Width = 180, Height = 26 };
                    sheet.Field("Hours slept",minutes); sheet.Field("Remove entry",clear);
                    if (sheet.ShowDialog(this) != DialogResult.OK) return false;
                    month.sleep[day] = clear.Checked ? (double?)null : (double)minutes.Value;
                }
                else
                {
                    var value = Ui.Select(Moods,month.mood[day] ?? 0); sheet.Field("How did you feel?",value);
                    if (sheet.ShowDialog(this) != DialogResult.OK) return false;
                    month.mood[day] = value.SelectedIndex == 0 ? (int?)null : value.SelectedIndex;
                }
                return true;
            }
        }
        private void ExportJournal()
        {
            using (var file = new SaveFileDialog { Filter = "JSON|*.json",FileName = "StudySpace-" + Data.tracker.active + ".json" })
            {
                if (file.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(file.FileName,Store.Json.Serialize(new JournalTransfer { format="studyspace-tracker",version=1,
                    month=Data.tracker.active,data=Data.tracker.Current() }),Store.Utf8); Report("Journal exported."); }
                catch (Exception error) { Report(error.Message); }
            }
        }
        private void ImportJournal()
        {
            using (var file = new OpenFileDialog { Filter = "JSON|*.json" })
            {
                if (file.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var payload = Store.Json.Deserialize<JournalTransfer>(File.ReadAllText(file.FileName,Store.Utf8));
                    if (payload == null || payload.format != "studyspace-tracker" || payload.version != 1 || !Store.ValidMonth(payload.month,payload.data))
                        throw new InvalidDataException("Choose a valid StudySpace journal JSON file.");
                    if (Data.tracker.months.ContainsKey(payload.month) && !Ui.Confirm(this,"Replace the recorded month?")) return;
                    Data.tracker.months[payload.month] = payload.data; Data.tracker.active = payload.month;
                    Save(); ShowPage("Habit Tracker"); Report("Journal imported.");
                }
                catch (Exception error) { MessageBox.Show(this,error.Message,"Could not import",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
            }
        }
        private sealed class JournalGrid : DataGridView
        {
            private readonly JournalMonth month;
            internal JournalGrid(JournalMonth data)
            {
                month = data; Dock = DockStyle.Fill; ReadOnly = true; AllowUserToAddRows = false;
                AllowUserToResizeRows = false; AllowUserToResizeColumns = false; RowHeadersVisible = false;
                SelectionMode = DataGridViewSelectionMode.CellSelect; MultiSelect = false; EnableHeadersVisualStyles = false;
                BackgroundColor = Ui.Paper; GridColor = Ui.Edge; ColumnHeadersHeight = 28;
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle {BackColor=Ui.Surface,ForeColor=Ui.Ink,Font=Ui.Bold};
                DefaultCellStyle = new DataGridViewCellStyle {BackColor=Ui.Paper,ForeColor=Ui.Ink,Font=Ui.Small,SelectionBackColor=Ui.Surface,SelectionForeColor=Ui.Ink};
                RowTemplate.Height = 28; DoubleBuffered = true;
                Columns.Add(Column("Daily habits",170)); Columns[0].Frozen = true;
                for (int i = 1; i <= 30; i++)
                {
                    Columns.Add(Column(i.ToString(CultureInfo.InvariantCulture),33));
                    Columns[i].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    Columns[i].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
                }
                Columns.Add(Column("Rate",62));
                Rows.Add(month.habits.Count+2);
                Rows[month.habits.Count].Height = 149;
                Rows[month.habits.Count + 1].Height = 149;
                Rows[month.habits.Count].Cells[0].Value = "SLEEP  /  hours";
                Rows[month.habits.Count+1].Cells[0].Value = "MOOD  /  rating";
                Sync();
            }
            internal void ApplyAtCurrent() { OnCellClick(new DataGridViewCellEventArgs(CurrentCell.ColumnIndex,CurrentCell.RowIndex)); }
            internal void Sync()
            {
                for (int r = 0; r < month.habits.Count; r++)
                {
                    Habit habit = month.habits[r];
                    Rows[r].Cells[0].Value = habit.title;
                    Rows[r].Cells[31].Value = Pct(habit.marks.Count(m => m == 1),30);
                    for (int d = 0; d < 30; d++)
                    {
                        var cell = Rows[r].Cells[d+1];
                        int value = habit.marks[d] ?? 0;
                        cell.Value = value == 1 ? "✓" : value == 2 ? "×" : "";
                        cell.Style.BackColor = value == 1 ? Color.FromArgb(215,232,204) : value == 2 ? Color.FromArgb(248,219,211) : Ui.Paper;
                        cell.Style.ForeColor = value == 1 ? Color.FromArgb(38,88,49) : value == 2 ? Color.FromArgb(134,55,48) : Ui.Ink;
                        cell.ToolTipText = habit.title + " · Day " + (d+1) + ": " + (value == 1 ? "Completed" : value == 2 ? "Missed" : "Empty");
                    }
                }
                for (int d = 0; d < 30; d++)
                {
                    Rows[month.habits.Count].Cells[d+1].ToolTipText = month.sleep[d].HasValue ?
                        "Day " + (d+1) + " · " + month.sleep[d].Value + " hours" : "Click to log sleep for day " + (d+1);
                    Rows[month.habits.Count+1].Cells[d+1].ToolTipText = month.mood[d].HasValue ?
                        "Day " + (d+1) + " · " + Moods[month.mood[d].Value] : "Click to log mood for day " + (d+1);
                }
                Invalidate();
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Chart(e.Graphics,month.habits.Count,month.sleep,0,10);
                Chart(e.Graphics,month.habits.Count+1,month.mood.Select(n => n.HasValue ? (double?)n.Value : null).ToArray(),1,5);
            }
            private void Chart(Graphics g,int row,double?[] values,int min,int max)
            {
                if (!Rows[row].Displayed) return;
                Rectangle bounds = GetRowDisplayRectangle(row,false);
                int start = Columns[0].Width + 1;
                int limit = GetCellDisplayRectangle(31,row,true).Left;
                if (limit <= start) limit = ClientSize.Width - (Controls.OfType<VScrollBar>().Any(c => c.Visible) ? SystemInformation.VerticalScrollBarWidth : 2);
                var state = g.Save();
                g.SetClip(new Rectangle(start,Math.Max(ColumnHeadersHeight,bounds.Top),Math.Max(1,limit-start),
                    Math.Max(1,Math.Min(bounds.Bottom,ClientSize.Height-17)-Math.Max(ColumnHeadersHeight,bounds.Top))));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Func<double,float> y = value => (float)(bounds.Bottom-14 - (bounds.Height-28)*(value-min)/(max-min));
                using (var line = new Pen(Ui.Edge))
                using (var curve = new Pen(max==10 ? Ui.Ink : Color.FromArgb(108,130,66),2))
                using (var dot = new SolidBrush(curve.Color))
                {
                    for (int v = min; v <= max; v++) g.DrawLine(line,start,y(v),limit,y(v));
                    PointF? previous = null;
                    for (int d = 0; d < 30; d++)
                    {
                        if (!values[d].HasValue) continue;
                        Rectangle cell = GetCellDisplayRectangle(d+1,row,false);
                        if (cell.IsEmpty) continue;
                        var point = new PointF(cell.Left+cell.Width/2f,y(values[d].Value));
                        if (previous.HasValue) g.DrawLine(curve,previous.Value,point);
                        g.FillEllipse(dot,point.X-3,point.Y-3,6,6); previous = point;
                    }
                }
                g.Restore(state);
                state = g.Save();
                g.SetClip(new Rectangle(120,Math.Max(ColumnHeadersHeight,bounds.Top),50,
                    Math.Max(1,Math.Min(bounds.Bottom,ClientSize.Height-17)-Math.Max(ColumnHeadersHeight,bounds.Top))));
                using (var text = new SolidBrush(Ui.Muted))
                    for (int v = min; v <= max; v++) g.DrawString(v.ToString(),Ui.Small,text,142,y(v)-7);
                g.Restore(state);
            }
        }
    }
}
