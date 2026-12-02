using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace StudySpace
{
    public sealed class Workspace
    {
        public int version { get; set; }
        public Preferences settings { get; set; }
        public TimerState timer { get; set; }
        public List<FocusRecord> sessions { get; set; }
        public List<StudyTask> tasks { get; set; }
        public List<Note> notes { get; set; }
        public List<Book> docs { get; set; }
        public List<Collection> collections { get; set; }
        public List<ReadRecord> reading { get; set; }
        public Journal tracker { get; set; }
        public AudioData audio { get; set; }

        public Workspace()
        {
            version = 1;
            settings = new Preferences();
            timer = new TimerState();
            sessions = new List<FocusRecord>();
            tasks = new List<StudyTask>();
            notes = new List<Note>();
            docs = new List<Book>();
            collections = new List<Collection>();
            reading = new List<ReadRecord>();
            audio = new AudioData();
            tracker = new Journal();
        }
    }

    public sealed class Preferences
    {
        public string theme { get; set; }
        public int focus { get; set; }
        public int @short { get; set; }
        public int @long { get; set; }
        public int every { get; set; }
        public int goal { get; set; }
        public bool chime { get; set; }
        public Preferences() { theme = "paper"; focus = 25; @short = 5; @long = 15; every = 4; goal = 60; }
    }
    public sealed class TimerState
    {
        public string mode { get; set; }
        public int remaining { get; set; }
        public long? until { get; set; }
        public int round { get; set; }
        public string task { get; set; }
        public int planned { get; set; }
        public TimerState() { mode = "focus"; remaining = 1500; planned = 25; }
    }
    public sealed class FocusRecord
    {
        public long at { get; set; }
        public string date { get; set; }
        public int minutes { get; set; }
        public string task { get; set; }
        public string title { get; set; }
    }
    public sealed class StudyTask
    {
        public string id { get; set; }
        public string title { get; set; }
        public string date { get; set; }
        public string time { get; set; }
        public int minutes { get; set; }
        public string priority { get; set; }
        public string subject { get; set; }
        public string book { get; set; }
        public bool done { get; set; }
        public StudyTask() { id = Store.Id(); date = Store.Today; priority = "normal"; }
    }
    public sealed class Note
    {
        public string id { get; set; }
        public string title { get; set; }
        public string body { get; set; }
        public string folder { get; set; }
        public string tags { get; set; }
        public long updated { get; set; }
        public string journal { get; set; }
        public SourceLink source { get; set; }
        public Note() { id = Store.Id(); title = body = folder = tags = ""; updated = Store.Now; }
    }
    public sealed class SourceLink { public string id { get; set; } public int page { get; set; } }
    public sealed class Collection
    {
        public string id { get; set; }
        public string title { get; set; }
        public override string ToString() { return title; }
    }
    public sealed class Book
    {
        public string id { get; set; }
        public string title { get; set; }
        public string filename { get; set; }
        public string type { get; set; }
        public string collection { get; set; }
        public int tone { get; set; }
        public int page { get; set; }
        public int pages { get; set; }
        public int progress { get; set; }
        public bool favorite { get; set; }
        public long added { get; set; }
        public long last { get; set; }
        public List<Annotation> ann { get; set; }
        public List<int> visited { get; set; }
        public Dictionary<string, object> epubPrefs { get; set; }
        public Book() { page = 1; ann = new List<Annotation>(); visited = new List<int>(); id = Store.Id(); added = Store.Now; }
    }
    public sealed class Annotation
    {
        public string id { get; set; }
        public string text { get; set; }
        public string type { get; set; }
        public string color { get; set; }
        public int page { get; set; }
        public List<float[]> rects { get; set; }
        public List<float[]> points { get; set; }
        public Annotation() { id = Store.Id(); text = ""; color = "gold"; }
    }
    public sealed class ReadRecord
    {
        public string id { get; set; }
        public string date { get; set; }
        public int seconds { get; set; }
        public List<int> pages { get; set; }
        public ReadRecord() { pages = new List<int>(); }
    }
    public sealed class Journal
    {
        public string active { get; set; }
        public Dictionary<string, JournalMonth> months { get; set; }
        public Journal() { active = "2026-11"; months = new Dictionary<string, JournalMonth>(); }
        public JournalMonth Current()
        {
            JournalMonth month;
            if (!months.TryGetValue(active, out month))
            {
                month = new JournalMonth();
                foreach (string title in new[] { "Wake up at 5 AM", "Pray 5 daily prayers", "Read Quran / 20 pages", "Eat healthy",
                    "10k steps", "Drink 2L water", "Plank > 2 mins", "Study > 2 hrs", "Revise topic", "Screen time < 3 hrs",
                    "Clean the room", "Prepare for tomorrow", "No soft drinks", "Shower", "No procrastination" })
                    month.habits.Add(new Habit { title = title });
                months.Add(active, month);
            }
            return month;
        }
    }
    public sealed class JournalMonth
    {
        public string title { get; set; }
        public string label { get; set; }
        public List<Habit> habits { get; set; }
        public double?[] sleep { get; set; }
        public int?[] mood { get; set; }
        public JournalMonth()
        {
            title = "Trying to be 1% better"; label = ""; habits = new List<Habit>();
            sleep = new double?[30]; mood = new int?[30];
        }
    }
    public sealed class Habit
    {
        public string id { get; set; }
        public string title { get; set; }
        public int?[] marks { get; set; }
        public Habit() { id = Store.Id(); marks = new int?[30]; }
    }
    public sealed class JournalTransfer
    {
        public string format { get; set; }
        public int version { get; set; }
        public string month { get; set; }
        public JournalMonth data { get; set; }
    }
    public sealed class AudioData
    {
        public int volume { get; set; }
        public bool muted { get; set; }
        public string playlist { get; set; }
        public Dictionary<string, int> mix { get; set; }
        public List<Playlist> playlists { get; set; }
        public AudioData()
        {
            volume = 50; playlist = "rainy"; mix = new Dictionary<string, int> { {"rain",45} };
            playlists = new List<Playlist> {
                new Playlist { id="rainy", title="Soft Rain", mix=new Dictionary<string,int>{{"rain",45}} },
                new Playlist { id="deep", title="Deep Concentration", mix=new Dictionary<string,int>{{"brown",52}} },
                new Playlist { id="coast", title="Slow Coast", mix=new Dictionary<string,int>{{"ocean",55},{"wind",16}} },
                new Playlist { id="library", title="Quiet Library", mix=new Dictionary<string,int>{{"library",42},{"brown",18}} },
                new Playlist { id="silence", title="Complete Silence", mix=new Dictionary<string,int>() }
            };
        }
    }
    public sealed class Playlist
    {
        public string id { get; set; }
        public string title { get; set; }
        public Dictionary<string, int> mix { get; set; }
        public override string ToString() { return title; }
    }
    public sealed class BackupManifest
    {
        public Workspace state { get; set; }
        public List<long> items { get; set; }
    }

    internal sealed class Store
    {
        internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 128 * 1024 * 1024 };
        internal static readonly Encoding Utf8 = new UTF8Encoding(false);
        internal static string Id() { return Guid.NewGuid().ToString("D"); }
        internal static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); } }
        internal static string Today { get { return Day(DateTime.Today); } }
        internal static string Day(DateTime date) { return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        internal static string Month(DateTime date) { return date.ToString("yyyy-MM", CultureInfo.InvariantCulture); }
        internal static DateTime Date(string input)
        {
            DateTime date;
            return DateTime.TryParseExact(input, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ? date : DateTime.Today;
        }
        internal readonly string Root;
        internal Workspace Data;
        private readonly string workspace;

        internal Store(string root)
        {
            Root = root;
            workspace = Path.Combine(root, "workspace.json");
            Directory.CreateDirectory(Path.Combine(root, "Books"));
            Data = File.Exists(workspace) ? Json.Deserialize<Workspace>(File.ReadAllText(workspace, Utf8)) : new Workspace();
            Validate(Data);
        }
        internal void Save() { WriteData(Data); }
        private void WriteData(Workspace next)
        {
            string temp = workspace + ".tmp";
            File.WriteAllText(temp, Json.Serialize(next), Utf8);
            if (File.Exists(workspace)) File.Replace(temp, workspace, null);
            else File.Move(temp, workspace);
        }
        internal string BookPath(Book book)
        {
            Guid id;
            if (!Guid.TryParse(book.id, out id) || (book.type != "pdf" && book.type != "epub"))
                throw new InvalidDataException("Invalid book ID or type.");
            return Path.Combine(Root, "Books", id.ToString("D") + "." + book.type);
        }
        internal void Export(string file)
        {
            var manifest = new BackupManifest { state = Data, items = new List<long>() };
            foreach (Book b in Data.docs) manifest.items.Add(new FileInfo(BookPath(b)).Length);
            byte[] bytes = Utf8.GetBytes(Json.Serialize(manifest));
            using (FileStream stream = File.Create(file))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Utf8.GetBytes("STUDYSP1"));
                writer.Write(bytes.Length);
                writer.Write(bytes);
                foreach (Book b in Data.docs)
                    using (FileStream source = File.OpenRead(BookPath(b))) source.CopyTo(stream);
            }
        }
        internal void Import(string file)
        {
            var staged = new List<string>();
            var old = Data.docs.Select(BookPath).ToList();
            try
            {
                using (var stream = File.OpenRead(file))
                using (var reader = new BinaryReader(stream))
                {
                    if (Utf8.GetString(reader.ReadBytes(8)) != "STUDYSP1") throw new InvalidDataException("Choose a .studyspace backup.");
                    int size = reader.ReadInt32();
                    if (size <= 0 || size > 16 * 1024 * 1024 || size > stream.Length - 12) throw new InvalidDataException("Backup metadata is incomplete.");
                    var manifest = Json.Deserialize<BackupManifest>(Utf8.GetString(reader.ReadBytes(size)));
                    if (manifest == null || manifest.items == null) throw new InvalidDataException("Invalid backup.");
                    Workspace next = manifest.state;
                    Validate(next);
                    if (manifest.items.Count != next.docs.Count || manifest.items.Any(n => n <= 0 || n > 150L * 1024 * 1024) ||
                        stream.Length - stream.Position != manifest.items.Sum()) throw new InvalidDataException("Backup books are incomplete.");
                    var ids = new Dictionary<string,string>();
                    byte[] buffer = new byte[65536];
                    for (int i = 0; i < next.docs.Count; i++)
                    {
                        Book b = next.docs[i];
                        ids.Add(b.id,Id());
                        b.id = ids[b.id];
                        string output = BookPath(b);
                        staged.Add(output);
                        using (FileStream destination = File.Create(output))
                        {
                            long left = manifest.items[i];
                            while (left > 0)
                            {
                                int read = stream.Read(buffer,0,(int)Math.Min(left,buffer.Length));
                                if (read == 0) throw new EndOfStreamException();
                                destination.Write(buffer,0,read);
                                left -= read;
                            }
                        }
                    }
                    foreach (Note n in next.notes)
                        if (n.source != null && ids.ContainsKey(n.source.id)) n.source.id = ids[n.source.id];
                    foreach (StudyTask t in next.tasks)
                        if (!String.IsNullOrEmpty(t.book) && ids.ContainsKey(t.book)) t.book = ids[t.book];
                    foreach (ReadRecord r in next.reading)
                        if (!String.IsNullOrEmpty(r.id) && ids.ContainsKey(r.id)) r.id = ids[r.id];
                    WriteData(next);
                    Data = next;
                }
            }
            catch
            {
                foreach (string path in staged) RemoveFile(path);
                throw;
            }
            foreach (string path in old) RemoveFile(path);
        }
        internal static void RemoveFile(string path)
        {
            try { File.Delete(path); } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
        internal static bool ValidMonth(string month, JournalMonth value)
        {
            return month != null && Regex.IsMatch(month, @"^\d{4}-(0[1-9]|1[0-2])$") && value != null &&
                value.habits != null && value.sleep != null && value.sleep.Length == 30 && value.mood != null && value.mood.Length == 30 &&
                value.sleep.All(v => !v.HasValue || (v.Value >= 0 && v.Value <= 10 && v.Value * 2 == Math.Floor(v.Value * 2))) &&
                value.mood.All(v => !v.HasValue || (v.Value >= 1 && v.Value <= 5)) &&
                value.habits.All(h => h != null && h.marks != null && h.marks.Length == 30 && h.marks.All(m => !m.HasValue || m.Value >= 0 && m.Value <= 2));
        }
        private static void Validate(Workspace next)
        {
            if (next == null || next.version != 1 || next.settings == null || next.timer == null || next.sessions == null ||
                next.docs == null || next.notes == null || next.tasks == null || next.collections == null || next.reading == null ||
                next.audio == null || next.audio.mix == null || next.audio.playlists == null || next.tracker == null || next.tracker.months == null ||
                next.tracker.active == null || !Regex.IsMatch(next.tracker.active, @"^\d{4}-(0[1-9]|1[0-2])$") ||
                next.tracker.months.Any(pair => !ValidMonth(pair.Key, pair.Value)))
                throw new InvalidDataException("Invalid workspace data.");
            next.settings.focus = Math.Max(1,Math.Min(180,next.settings.focus));
            next.settings.@short = Math.Max(1,Math.Min(60,next.settings.@short));
            next.settings.@long = Math.Max(1,Math.Min(120,next.settings.@long));
            next.settings.every = Math.Max(1,Math.Min(12,next.settings.every));
            next.settings.goal = Math.Max(1,Math.Min(1440,next.settings.goal));
            foreach (Book b in next.docs)
            {
                if (b == null) throw new InvalidDataException("Missing book metadata.");
                b.ann = b.ann ?? new List<Annotation>();
                b.visited = b.visited ?? new List<int>();
            }
        }
    }
}
