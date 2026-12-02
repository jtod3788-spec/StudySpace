using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace StudySpace
{
    internal sealed partial class MainWindow
    {
        private string libraryCollection = "all";
        private string libraryFilter = "";
        private int librarySort;
        private string noteFolder = "", noteFilter = "";
        private bool notePreview;
        private static string NoteTitle(Note note) { return String.IsNullOrWhiteSpace(note.title) ? "Untitled note" : note.title; }

        private static DataGridView Grid()
        {
            var g = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
                AllowUserToDeleteRows = false, AllowUserToResizeRows = false, MultiSelect = false, RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = Ui.Paper, GridColor = Ui.Edge,
                BorderStyle = BorderStyle.FixedSingle, EnableHeadersVisualStyles = false, Font = Ui.Body, ShowCellToolTips = true };
            g.RowTemplate.Height = 29;
            g.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Ui.Paper, ForeColor = Ui.Ink,
                SelectionBackColor = Ui.Active, SelectionForeColor = Ui.Inverse };
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Ui.Surface, ForeColor = Ui.Ink, Font = Ui.Bold };
            return g;
        }
        private static DataGridViewTextBoxColumn Column(string name, int width, bool fill = false)
        {
            return new DataGridViewTextBoxColumn { Name = name, HeaderText = name, Width = width,
                MinimumWidth = Math.Min(45,width), SortMode = DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None };
        }
        private static T Selection<T>(DataGridView g) where T : class
        {
            return g.CurrentRow == null ? null : g.CurrentRow.Tag as T;
        }
        private void BuildLibrary()
        {
            var host = new Panel { BackColor = Ui.Bg };
            var g = Grid();
            g.Columns.AddRange(Column("Title",220,true),Column("Format",73),Column("Read",68),Column("Collection",122),Column("Favorite",76));
            var search = Ui.TextBox(libraryFilter,158); search.AccessibleName = "Search books";
            var cats = new[] { new Collection { id="all", title="All books" },new Collection { id="favorites", title="Favorites" } }.Concat(Data.collections).ToArray();
            var collection = Ui.Select(cats.Select(x => x.title).ToArray(),Math.Max(0,Array.FindIndex(cats,c => c.id == libraryCollection)));
            var sort = Ui.Select(new[]{"Recently opened","Title A–Z"},librarySort);
            Action refill = () => {
                g.Rows.Clear();
                var books = Data.docs.Where(b => (libraryCollection == "all" || libraryCollection == "favorites" && b.favorite || b.collection == libraryCollection) &&
                    (b.title ?? "").IndexOf(libraryFilter,StringComparison.CurrentCultureIgnoreCase) >= 0);
                books = librarySort == 0 ? books.OrderByDescending(b => b.last > 0 ? b.last : b.added) : books.OrderBy(b => b.title);
                foreach (Book book in books)
                {
                    Collection cat = Data.collections.FirstOrDefault(c => c.id == book.collection);
                    int index = g.Rows.Add(book.title,book.type.ToUpperInvariant(),book.progress + "%",cat == null ? "" : cat.title,book.favorite ? "Yes" : "");
                    g.Rows[index].Tag = book;
                }
            };
            search.TextChanged += (s,e) => { libraryFilter = search.Text; refill(); };
            collection.SelectedIndexChanged += (s,e) => { libraryCollection = cats[collection.SelectedIndex].id; refill(); };
            sort.SelectedIndexChanged += (s,e) => { librarySort = sort.SelectedIndex; refill(); };
            var actions = Ui.Row(Ui.Button("Import PDF / EPUB",ImportBooks,true),Ui.Button("Open",() => {
                Book b = Selection<Book>(g); if (b != null) OpenBook(b);
            }),Ui.Button("Edit book",() => {
                Book b = Selection<Book>(g); if (b != null) EditBook(b);
            }),Ui.Button("Favorite",() => {
                Book b = Selection<Book>(g);
                if (b != null) { b.favorite = !b.favorite; Save(); refill(); }
            }),Ui.Button("New collection",() => {
                string title = Ui.Ask(this,"New collection","Name");
                if (!String.IsNullOrWhiteSpace(title))
                {
                    var c = new Collection { id=Store.Id(), title=title };
                    Data.collections.Add(c); libraryCollection=c.id; Save(); ShowPage("Library");
                }
            }));
            var tools = Ui.Row(Ui.Label("Search",Ui.Bold),search,collection,sort);
            g.CellDoubleClick += (s,e) => { if (e.RowIndex >= 0) OpenBook(g.Rows[e.RowIndex].Tag as Book); };
            host.Controls.Add(g); host.Controls.Add(tools); host.Controls.Add(actions);
            refill();
            Place("Library","Import your books and return to your last page or chapter.",host);
        }
        private void ImportBooks()
        {
            using (var picker = new OpenFileDialog { Title = "Import books", Filter = "PDF and EPUB|*.pdf;*.epub", Multiselect = true })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                int added = 0;
                foreach (string source in picker.FileNames)
                {
                    string type = Path.GetExtension(source).TrimStart('.').ToLowerInvariant();
                    Book book = new Book { type = type, title = Path.GetFileNameWithoutExtension(source), filename = Path.GetFileName(source),
                        tone = Data.docs.Count % 5 };
                    try
                    {
                        if (new FileInfo(source).Length > 150L * 1024 * 1024) throw new InvalidDataException("Books must be under 150 MB.");
                        if (type == "epub")
                        {
                            var epub = Epub.Load(source);
                            book.title = epub.Title ?? book.title; book.pages = epub.Chapters.Count;
                        }
                        else if (type == "pdf")
                        {
                            using (var stream = File.OpenRead(source))
                            {
                                byte[] first = new byte[1024];
                                int read = stream.Read(first,0,first.Length);
                                if (!System.Text.Encoding.ASCII.GetString(first,0,read).Contains("%PDF-")) throw new InvalidDataException("The file is not a PDF.");
                            }
                        }
                        else throw new InvalidDataException("Choose a PDF or EPUB file.");
                        File.Copy(source,store.BookPath(book));
                        Data.docs.Add(book); added++;
                    }
                    catch (Exception error)
                    {
                        MessageBox.Show(this,book.filename + Environment.NewLine + error.Message,"Could not import",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    }
                }
                if (added > 0) { libraryCollection = "all"; libraryFilter = ""; Save(); ShowPage("Library"); Report(added + " books imported."); }
            }
        }
        private void EditBook(Book book)
        {
            using (var sheet = new Sheet("Edit book"))
            {
                var title = Ui.TextBox(book.title);
                var choices = new[] { new Collection { id="",title="No collection" } }.Concat(Data.collections).ToArray();
                var collection = Ui.Select(choices.Select(c => c.title).ToArray(),Math.Max(0,Array.FindIndex(choices,c => c.id == book.collection)));
                var delete = new CheckBox { Text = "Remove this book and its annotations", Height = 27 };
                sheet.Field("Title",title); sheet.Field("Collection",collection); sheet.Field("Remove from library",delete);
                if (sheet.ShowDialog(this) != DialogResult.OK) return;
                if (delete.Checked)
                {
                    if (!Ui.Confirm(this,"Remove this book from StudySpace? Your original file will be kept.")) return;
                    Data.docs.Remove(book); Save(); Store.RemoveFile(store.BookPath(book));
                }
                else
                {
                    if (!String.IsNullOrWhiteSpace(title.Text)) book.title = title.Text.Trim();
                    book.collection = choices[collection.SelectedIndex].id; Save();
                }
                ShowPage("Library");
            }
        }
        private void OpenBook(Book book, int page = 0)
        {
            if (book == null) return;
            ShowPage("Library");
            while (viewport.Controls.Count > 0) viewport.Controls[0].Dispose();
            view = "Reading";
            trail.Text = "Library  /  Reader";
            reader = new ReaderView(this,store,book,page,() => ShowPage("Library"),(content,from) => {
                Note note = NewNote();
                note.title = book.title + " · " + from;
                note.body = content; note.folder = "Reading"; note.source = new SourceLink {id=book.id,page=from};
                Save(); ShowPage("Notes");
            });
            reader.Dock = DockStyle.Fill;
            viewport.Controls.Add(reader);
            reader.Open();
        }

        private void BuildNotes()
        {
            var host = new Panel { BackColor = Ui.Bg };
            var table = Ui.Columns(31);
            var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0,0,12,0) };
            var items = Ui.List();
            items.DisplayMember = "Label";
            var search = Ui.TextBox(noteFilter,140);
            var folders = new[] {""}.Concat(Data.notes.Select(n => n.folder ?? "").Where(n => n.Length > 0).Distinct().OrderBy(n => n)).ToArray();
            var folder = Ui.Select(folders.Select(f => f == "" ? "All folders" : f).ToArray(),Math.Max(0,Array.IndexOf(folders,noteFolder)));
            left.Controls.Add(items); left.Controls.Add(Ui.Row(search,folder)); table.Controls.Add(left,0,0);
            search.AccessibleName = "Find notes";
            var editor = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Paper, Padding = new Padding(10) };
            table.Controls.Add(editor,1,0);
            Note current = Data.notes.FirstOrDefault(n => n.id == noteId);
            if (current == null) current = Data.notes.OrderByDescending(n => n.updated).FirstOrDefault();
            if (current != null) noteId = current.id;
            bool loading = false;
            Action filter = () => {
                loading = true;
                items.Items.Clear();
                foreach (var note in Data.notes.OrderByDescending(n => n.updated))
                {
                    if (noteFolder != "" && noteFolder != note.folder) continue;
                    if ((NoteTitle(note) + " " + note.body + " " + note.tags).IndexOf(noteFilter,StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                    int i = items.Items.Add(new NoteChoice(note));
                    if (note.id == noteId) items.SelectedIndex = i;
                }
                loading = false;
            };
            Action draw = () => {
                while (editor.Controls.Count > 0) editor.Controls[0].Dispose();
                if (current == null) { editor.Controls.Add(Ui.Label("Create a note to start writing.",Ui.Heading)); return; }
                Note n = current;
                var title = Ui.TextBox(n.title,300); title.Dock = DockStyle.Top; title.Font = Ui.Heading;
                title.AccessibleName = "Note title";
                var folderName = Ui.TextBox(n.folder,145); var tags = Ui.TextBox(n.tags,190);
                var body = new RichTextBox { Dock = DockStyle.Fill, BackColor = Ui.Paper, ForeColor = Ui.Ink,
                    Font = Ui.Body, BorderStyle = BorderStyle.FixedSingle, ReadOnly = notePreview, DetectUrls = false, AccessibleName = "Note content" };
                if (notePreview) RenderMarkdown(body,n.body);
                else body.Text = n.body ?? "";
                title.TextChanged += (s,e) => { n.title = title.Text; n.updated = Store.Now; SaveSoon(); filter(); };
                folderName.TextChanged += (s,e) => { n.folder = folderName.Text; n.updated = Store.Now; SaveSoon(); };
                tags.TextChanged += (s,e) => { n.tags = tags.Text; n.updated = Store.Now; SaveSoon(); };
                body.TextChanged += (s,e) => { if (!notePreview) { n.body = body.Text; n.updated = Store.Now; SaveSoon(); } };
                var toolbar = Ui.Row(Ui.Button("Write",() => { notePreview=false; if (noteId == n.id) ShowPage("Notes"); },!notePreview),
                    Ui.Button("Preview",() => { notePreview=true; if (noteId == n.id) ShowPage("Notes"); },notePreview),
                    Ui.Button("Linked notes",() => OpenLinkedNotes(n)),
                    Ui.Button("Delete",() => {
                        if (Ui.Confirm(this,"Delete this note?")) { Data.notes.Remove(n); noteId=null; Save(); ShowPage("Notes"); }
                    }));
                if (n.source != null)
                {
                    var book = Data.docs.FirstOrDefault(b => b.id == n.source.id);
                    if (book != null) toolbar.Controls.Add(Ui.Button("Open source",() => OpenBook(book,n.source.page)));
                }
                editor.Controls.Add(body); editor.Controls.Add(toolbar);
                editor.Controls.Add(Ui.Row(Ui.Label("Folder"),folderName,Ui.Label("Tags"),tags)); editor.Controls.Add(title);
            };
            items.SelectedIndexChanged += (s,e) => {
                var pick = items.SelectedItem as NoteChoice;
                if (loading || pick == null) return;
                current = pick.Note; noteId = current.id; draw();
            };
            search.TextChanged += (s,e) => { noteFilter = search.Text; filter(); };
            folder.SelectedIndexChanged += (s,e) => { noteFolder = folders[folder.SelectedIndex]; filter(); };
            var buttons = Ui.Row(Ui.Button("New note",() => {
                NewNote(); noteFilter = noteFolder = ""; notePreview=false; ShowPage("Notes");
            },true),Ui.Button("Daily journal",() => {
                Note note = Data.notes.FirstOrDefault(n => n.journal == Store.Today) ?? NewNote();
                if (note.journal == null)
                {
                    note.journal = Store.Today; note.title = "Journal · " + Store.Today; note.folder = "Journal";
                    note.body = "## What did I learn today?\n\n## What was difficult?\n\n## What should I study next?\n";
                }
                noteId = note.id; noteFilter = noteFolder = ""; notePreview=false; Save(); ShowPage("Notes");
            }));
            host.Controls.Add(table); host.Controls.Add(buttons);
            filter(); draw();
            Place("Notes","Write in Markdown and keep notes by folder or tag.",host);
        }
        private sealed class NoteChoice
        {
            public Note Note { get; private set; }
            public string Label { get { return NoteTitle(Note); } }
            public NoteChoice(Note note) { Note = note; }
        }
        private void OpenLinkedNotes(Note note)
        {
            var names = Regex.Matches(note.body ?? "",@"\[\[([^\]]+)\]\]").Cast<Match>().Select(m => m.Groups[1].Value);
            Note[] matches = Data.notes.Where(n => names.Any(name => String.Equals(n.title,name,StringComparison.CurrentCultureIgnoreCase))).ToArray();
            if (matches.Length == 0) { Report("Link a note by typing [[Note title]] in your text."); return; }
            using (var sheet = new Sheet("Linked notes"))
            {
                var pick = Ui.Select(matches.Select(NoteTitle).ToArray()); sheet.Field("Open note",pick);
                if (sheet.ShowDialog(this) == DialogResult.OK) { noteId = matches[pick.SelectedIndex].id; ShowPage("Notes"); }
            }
        }
        private static void RenderMarkdown(RichTextBox box, string markdown)
        {
            using (var header = new Font("Georgia",16,FontStyle.Bold))
            using (var quote = new Font(Ui.Body,FontStyle.Italic))
            using (var emphasis = new Font(Ui.Body,FontStyle.Bold))
            {
                foreach (string raw in (markdown ?? "").Replace("\r","").Split('\n'))
                {
                    string line = raw;
                    box.SelectionColor = Ui.Ink;
                    if (Regex.IsMatch(line,@"^#{1,6} "))
                    {
                        box.SelectionFont = header; box.AppendText(line.TrimStart('#',' ')+"\n"); continue;
                    }
                    if (line.StartsWith("> "))
                    {
                        box.SelectionFont = quote; box.SelectionColor = Ui.Muted; box.AppendText("    " + line.Substring(2) + "\n"); continue;
                    }
                    if (line.StartsWith("- ")) line = "  •  " + line.Substring(2);
                    int offset = 0;
                    foreach (Match part in Regex.Matches(line,@"\*\*([^*]+)\*\*|\*([^*]+)\*"))
                    {
                        box.SelectionFont = Ui.Body; box.AppendText(line.Substring(offset,part.Index-offset));
                        box.SelectionFont = part.Groups[1].Success ? emphasis : quote;
                        box.AppendText(part.Groups[1].Success ? part.Groups[1].Value : part.Groups[2].Value);
                        offset = part.Index+part.Length;
                    }
                    box.SelectionFont = Ui.Body; box.AppendText(line.Substring(offset)+"\n");
                }
                box.Select(0,0);
            }
        }

        private void BuildPlanner()
        {
            var host = new Panel { BackColor = Ui.Bg };
            var g = Grid();
            g.Columns.AddRange(Column("Done",60),Column("Task",196,true),Column("Date",92),Column("Time",66),Column("Minutes",69),Column("Priority",74));
            var date = new DateTimePicker { Width = 130, Value = plannerDay, Format = DateTimePickerFormat.Short, Margin = new Padding(0,4,7,5) };
            date.ValueChanged += (s,e) => { plannerDay = date.Value.Date; ShowPage("Planner"); };
            var row = Ui.Row(Ui.Button("New task",() => EditTask(new StudyTask {date=Store.Day(plannerDay)},true),true),
                Ui.Button("Today",() => { plannerDay = DateTime.Today; ShowPage("Planner"); }),date,
                Ui.Button("Day",() => {plannerWeek=false;ShowPage("Planner");},!plannerWeek),
                Ui.Button("Week",() => {plannerWeek=true;ShowPage("Planner");},plannerWeek),
                Ui.Button("Previous",() => {plannerDay=plannerDay.AddDays(plannerWeek?-7:-1);ShowPage("Planner");}),
                Ui.Button("Next",() => {plannerDay=plannerDay.AddDays(plannerWeek?7:1);ShowPage("Planner");}));
            var controls = Ui.Row(Ui.Button("Complete / reopen",() => {
                var t = Selection<StudyTask>(g); if (t != null) SetTaskDone(t);
            }),Ui.Button("Edit",() => {
                var t = Selection<StudyTask>(g); if (t != null) EditTask(t,false);
            }),Ui.Button("Start focus",() => {
                var t = Selection<StudyTask>(g); if (t != null) { AttachTask(t); if (!Data.timer.until.HasValue && Data.timer.task == t.id) ActivateTimer(); ShowPage("Focus Room"); }
            }),Ui.Button("Open linked book",() => {
                var t = Selection<StudyTask>(g); if (t != null) OpenBook(Data.docs.FirstOrDefault(b => b.id == t.book));
            }));
            DateTime start = plannerWeek ? plannerDay.AddDays(-(((int)plannerDay.DayOfWeek+6)%7)) : plannerDay;
            string from = Store.Day(start), to = Store.Day(start.AddDays(plannerWeek ? 6 : 0));
            foreach (StudyTask t in Data.tasks.Where(t => String.CompareOrdinal(t.date,from)>=0 && String.CompareOrdinal(t.date,to)<=0)
                .OrderBy(t => t.date).ThenBy(t => t.done).ThenBy(t => t.time))
            {
                int i = g.Rows.Add(t.done ? "✓" : "",t.title,t.date,t.time,t.minutes > 0 ? t.minutes.ToString() : "",t.priority);
                g.Rows[i].Tag = t;
                if (t.done) g.Rows[i].DefaultCellStyle.ForeColor = Ui.Muted;
            }
            g.CellDoubleClick += (s,e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 0) SetTaskDone((StudyTask)g.Rows[e.RowIndex].Tag); };
            host.Controls.Add(g); host.Controls.Add(controls); host.Controls.Add(row);
            Place("Planner","Schedule individual study tasks or plan your week.",host);
        }
        private void SetTaskDone(StudyTask task) { task.done = !task.done; Save(); ShowPage("Planner"); }
        private void EditTask(StudyTask task, bool create)
        {
            using (var sheet = new Sheet(create ? "New task" : "Edit task"))
            {
                var title = Ui.TextBox(task.title);
                var day = new DateTimePicker { Format = DateTimePickerFormat.Short, Value = Store.Date(task.date) };
                var time = Ui.TextBox(task.time);
                var duration = Ui.Number(task.minutes,0,1440);
                var priorities = new[] {"high","normal","low"};
                var priority = Ui.Select(priorities,Math.Max(0,Array.IndexOf(priorities,task.priority)));
                var subject = Ui.TextBox(task.subject);
                Book[] books = new[] {new Book{id="",title="No book"}}.Concat(Data.docs).ToArray();
                var book = Ui.Select(books.Select(b => b.title).ToArray(),Math.Max(0,Array.FindIndex(books,b => b.id == task.book)));
                var delete = new CheckBox { Text = "Remove this task", Height = 27 };
                sheet.Field("Title",title); sheet.Field("Date",day); sheet.Field("Start (optional, HH:mm)",time); sheet.Field("Minutes",duration);
                sheet.Field("Priority",priority); sheet.Field("Subject or goal",subject); sheet.Field("Linked book",book);
                if (!create) sheet.Field("Delete",delete);
                if (sheet.ShowDialog(this) != DialogResult.OK) return;
                if (delete.Checked)
                {
                    if (!Ui.Confirm(this,"Delete this task?")) return;
                    Data.tasks.Remove(task);
                }
                else
                {
                    TimeSpan parsed;
                    string value = time.Text.Trim();
                    if (String.IsNullOrWhiteSpace(title.Text) || (value.Length > 0 && !TimeSpan.TryParseExact(value,@"hh\:mm",CultureInfo.InvariantCulture,out parsed)))
                    { Report("Enter a title and use HH:mm for an optional start time."); return; }
                    task.title=title.Text.Trim(); task.date=Store.Day(day.Value); task.minutes=(int)duration.Value; task.time=value;
                    task.priority=priorities[priority.SelectedIndex]; task.subject=subject.Text.Trim(); task.book=books[book.SelectedIndex].id;
                    if (create) Data.tasks.Add(task);
                }
                plannerDay = day.Value.Date; Save(); ShowPage("Planner");
            }
        }

        private void BuildSettings()
        {
            var table = Ui.Columns();
            var left = new Panel { BackColor = Ui.Paper };
            var themeKeys = new[] {"paper","sepia","dark"};
            var theme = Ui.Select(new[]{"Warm light","Sepia","Dark"},Math.Max(0,Array.IndexOf(themeKeys,Data.settings.theme)));
            theme.SelectedIndexChanged += (s,e) => { Data.settings.theme=themeKeys[theme.SelectedIndex]; Ui.Theme(Data.settings.theme); Save(); ShowPage("Settings"); };
            var appearance = Ui.Row(theme,Ui.Button("Timer settings",EditTimer));
            var shortcuts = Ui.Label("Ctrl+N  New note\nCtrl+O  Import a book\nAlt+F   Open Focus Room",Ui.Body,Ui.Muted);
            shortcuts.Dock = DockStyle.Top; shortcuts.Padding = new Padding(0,16,0,0);
            left.Controls.Add(shortcuts); left.Controls.Add(appearance);
            table.Controls.Add(Ui.Card("Preferences",left),0,0);
            var right = new Panel { BackColor = Ui.Paper };
            var backup = Ui.Row(Ui.Button("Export workspace",ExportBackup,true),Ui.Button("Restore backup",RestoreBackup));
            var info = new Label { Text = "Backups contain your books, annotations, tasks, habits, and notes. You can also restore a .studyspace backup from the previous version.",
                ForeColor = Ui.Muted, Dock = DockStyle.Top, Height = 96, Padding = new Padding(1,16,0,0) };
            right.Controls.Add(info); right.Controls.Add(backup);
            table.Controls.Add(Ui.Card("Backup and transfer",right),1,0);
            Place("Settings","Adjust the workspace and manage your local data.",table);
        }
        private void ExportBackup()
        {
            using (var file = new SaveFileDialog { Filter = "StudySpace backup|*.studyspace", FileName = "StudySpace-" + Store.Today + ".studyspace" })
            {
                if (file.ShowDialog(this) != DialogResult.OK) return;
                try { store.Export(file.FileName); Report("Workspace backup exported."); }
                catch (Exception error) { Report("Backup failed: " + error.Message); }
            }
        }
        private void RestoreBackup()
        {
            using (var file = new OpenFileDialog { Filter = "StudySpace backup|*.studyspace" })
            {
                if (file.ShowDialog(this) != DialogResult.OK ||
                    !Ui.Confirm(this,"Replace the current workspace with this backup?")) return;
                try
                {
                    store.Import(file.FileName); noteId = null; ambient.Stop(); Ui.Theme(Data.settings.theme);
                    RefreshAudio(); ShowPage("Overview"); Report("Workspace restored.");
                }
                catch (Exception error) { MessageBox.Show(this,error.Message,"Could not restore backup",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
            }
        }
    }
}
