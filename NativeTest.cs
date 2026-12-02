using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace StudySpace
{
    internal static class NativeTest
    {
        internal static void Run(string[] args)
        {
            string log = args[1], epubFile = args[2], backup = args[3], snapshot = args[4];
            string root = Path.Combine(Path.GetDirectoryName(log),"Native-test-"+Store.Id());
            var store = new Store(root);
            store.Import(backup);
            Check(store.Data.docs.Count==2,"Earlier backup books did not load.");
            Check(store.Data.notes.Any(n => n.title=="A study note"),"Earlier backup notes did not load.");
            Check(store.Data.tracker.Current().sleep[1]==8.5,"Earlier backup journal did not load.");
            Check(store.Data.docs.SelectMany(d => d.ann).Any(a => a.type=="highlight"),"Earlier annotations were not migrated.");
            var restoredPdf = store.Data.docs.First(b => b.type=="pdf");
            using (PdfEngine pdf = PdfEngine.Open(store.BookPath(restoredPdf),null).GetAwaiter().GetResult())
            {
                Check(pdf.Count==2,"Wrong PDF page count.");
                using (var page = pdf.Page(2,1000,true).GetAwaiter().GetResult())
                {
                    Check(page.Bitmap.Width==1000,"Native PDF did not render.");
                    Check(!pdf.CanSearch || page.Text.IndexOf("Reader Needle",StringComparison.OrdinalIgnoreCase)>=0,"PDF text not found.");
                }
            }
            var epub = Epub.Load(epubFile);
            Check(epub.Title=="A Quiet Book" && epub.Chapters.Count==2 && epub.Text(1).Contains("A second moment"),"EPUB text did not load.");
            Check(!epub.Text(0).Contains("epubScriptExecuted"),"EPUB content was not reduced to reading text.");
            using (var wave=Ambient.BuildWave(store.Data.audio))
            using (var header=new BinaryReader(wave))
                Check(new string(header.ReadChars(4))=="RIFF" && wave.Length>48000,"Ambient sound was not generated.");

            string nativeBackup=Path.Combine(root,"after.studyspace");
            store.Export(nativeBackup);
            var fresh = new Store(Path.Combine(root,"roundtrip"));
            fresh.Import(nativeBackup);
            Check(fresh.Data.docs.All(b => File.Exists(fresh.BookPath(b))),"Native backup failed its own round trip.");

            using (var window = new MainWindow(fresh))
            {
                window.StartPosition=FormStartPosition.Manual; window.Location=new Point(-26000,-26000);
                window.ShowInTaskbar=false; window.Size=new Size(1190,775);
                window.Show();
                Application.DoEvents();
                Shot(window,snapshot);
                foreach (string route in new[]{"Focus Room","Library","Notes","Planner","Habit Tracker","Statistics","Settings","Overview"})
                {
                    var button = Find(window,route);
                    Check(button!=null,"Could not find "+route);
                    button.PerformClick(); Application.DoEvents();
                    if (route=="Habit Tracker")
                    {
                        var grid = Descendants(window).OfType<DataGridView>().First();
                        int before = fresh.Data.tracker.Current().habits[0].marks[0] ?? 0;
                        grid.CurrentCell=grid.Rows[0].Cells[1];
                        InvokeCell(grid,1,0);
                        Check((fresh.Data.tracker.Current().habits[0].marks[0] ?? 0)==(before+1)%3,"Habit did not cycle.");
                        grid.FirstDisplayedScrollingRowIndex=Math.Max(0,grid.Rows.Count-6);
                        Application.DoEvents();
                        Shot(window,Path.Combine(Path.GetDirectoryName(snapshot),"native-habits.png"));
                    }
                }
                Find(window,"Focus Room").PerformClick(); Application.DoEvents();
                Check(Find(window,"Resume")!=null || Find(window,"Start focus")!=null,"Missing focus action.");
                Button start = Find(window,"Resume") ?? Find(window,"Start focus");
                start.PerformClick(); Application.DoEvents();
                Check(fresh.Data.timer.until.HasValue,"Timer did not start.");
                Check(Find(window,"Pause")!=null,"Timer did not expose Pause.");
                Find(window,"Pause").PerformClick(); Application.DoEvents();
                Check(!fresh.Data.timer.until.HasValue,"Timer did not pause.");
                Find(window,"Library").PerformClick(); Application.DoEvents();
                var library=Descendants(window).OfType<DataGridView>().First();
                var rows=library.Rows.Cast<DataGridViewRow>();
                var row=rows.First(r=>((Book)r.Tag).type=="pdf");
                var original=(Book)row.Tag;
                library.CurrentCell=row.Cells[0]; Find(window,"Open").PerformClick();
                WaitFor(() => Descendants(window).Any(c => c.AccessibleName=="PDF page " + original.page),"PDF canvas did not open.");
                var pageControl=Descendants(window).First(c=>c.AccessibleName=="PDF page "+original.page);
                int count=original.ann.Count;
                DriveMouse(pageControl,"OnMouseDown",40,45);
                DriveMouse(pageControl,"OnMouseMove",135,75);
                DriveMouse(pageControl,"OnMouseUp",135,75);
                Check(original.ann.Count==count+1 && original.ann[0].type=="highlight","PDF markup did not save.");
                Find(window,"Bookmark").PerformClick();
                Shot(window,Path.Combine(Path.GetDirectoryName(snapshot),"native-reader.png"));
                window.Close();
            }
            File.WriteAllText(log,"Native Windows shell and navigation work. PDF rendering and marking, EPUB, focus, habit cycling, audio generation, migration, and backup round trip passed.");
        }
        private static Button Find(Control root,string label)
        {
            foreach (Control child in root.Controls)
            {
                if (child is Button && child.Text==label) return (Button)child;
                Button match=Find(child,label);
                if (match!=null) return match;
            }
            return null;
        }
        private static void Shot(Form window,string path)
        {
            using (var image=new Bitmap(window.Width,window.Height))
            {
                window.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));
                image.Save(path,ImageFormat.Png);
            }
        }
        private static System.Collections.Generic.IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control nested in Descendants(child)) yield return nested;
            }
        }
        private static void InvokeCell(DataGridView grid,int col,int row)
        {
            typeof(DataGridView).GetMethod("OnCellClick",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(grid,new object[]{new DataGridViewCellEventArgs(col,row)});
        }
        private static void DriveMouse(Control control,string method,int x,int y)
        {
            control.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(control,new object[]{new MouseEventArgs(MouseButtons.Left,1,x,y,0)});
        }
        private static void WaitFor(Func<bool> ready,string message)
        {
            var end=DateTime.Now.AddSeconds(7);
            while (!ready() && DateTime.Now<end) { Application.DoEvents(); Thread.Sleep(20); }
            Check(ready(),message);
        }
        private static void Check(bool value,string description) { if (!value) throw new InvalidOperationException(description); }
    }
}
