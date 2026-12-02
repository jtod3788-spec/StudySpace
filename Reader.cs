using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StudySpace
{
    internal sealed partial class MainWindow
    {
        private FormWindowState readingWindowState;
        private bool fullReader;
        internal void FullReader(bool enable)
        {
            if (enable == fullReader) return;
            fullReader = enable;
            var shell = (TableLayoutPanel)Controls[0];
            if (enable)
            {
                readingWindowState = WindowState;
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.Sizable;
                WindowState = readingWindowState;
            }
            shell.ColumnStyles[0].Width = enable ? 0 : 205;
        }
        internal bool ReaderFullscreen { get { return fullReader; } }
    }

    internal sealed class ReaderView : UserControl
    {
        private readonly MainWindow parent;
        private readonly Store store;
        private readonly Book book;
        private readonly Action exit;
        private readonly Action<string,int> copy;
        private readonly int requestedPage;
        private readonly bool isPdf;
        private readonly Panel stage;
        private readonly TableLayoutPanel split;
        private readonly Panel side;
        private readonly Label pageCount, zoomText;
        private readonly NumericUpDown pageNumber;
        private readonly ComboBox tool, color, tabs;
        private readonly ListBox items;
        private readonly TextBox filter;
        private readonly Button find;
        private readonly System.Windows.Forms.Timer resizeTimer;
        private readonly Dictionary<int,string> textCache = new Dictionary<int,string>();
        private readonly List<ReaderEntry> results = new List<ReaderEntry>();
        private PdfEngine pdf;
        private Epub epub;
        private RichTextBox readingText;
        private int zoom = 100, size = 17, version, searchToken, turns = 1, currentPage;
        private long readingSince, readingSave;
        private string epubTheme = "paper", epubFont = "Georgia";
        private int epubMargin = 29, epubLine = 1;
        private bool syncing, closed;
        private static readonly string[] Tools = {"Highlight","Underline","Strike","Freehand","Quotation"}, Colors = {"Gold","Sage","Blue","Rose"};

        internal ReaderView(MainWindow owner,Store data,Book publication,int page,Action leave,Action<string,int> copyNote)
        {
            parent=owner; store=data; book=publication; requestedPage=page; exit=leave; copy=copyNote; isPdf=book.type=="pdf";
            BackColor=Ui.Bg;
            var title = Ui.Label(book.title,Ui.Heading); title.AutoSize = false; title.Width = 460; title.Height = 36; title.AutoEllipsis = true;
            var top = Ui.Row(Ui.Button("Library",exit),title,Ui.Button("Full screen",() => parent.FullReader(!parent.ReaderFullscreen)));
            pageNumber = Ui.Number(1,1,99999,65);
            pageNumber.AccessibleName = "Page or chapter number";
            pageCount = Ui.Label("/ —",Ui.Mono);
            zoomText = Ui.Label("100%",Ui.Mono);
            var layout = Ui.Select(new[]{"Single page","Two pages"}); layout.Width=105;
            var navigation = Ui.Row(Ui.Button("‹",() => Navigate(currentPage-turns)),pageNumber,pageCount,
                Ui.Button("›",() => Navigate(currentPage+turns)));
            if (isPdf)
            {
                navigation.Controls.Add(Ui.Button("−",() => Zoom(-15))); navigation.Controls.Add(zoomText);
                navigation.Controls.Add(Ui.Button("+",() => Zoom(15))); navigation.Controls.Add(layout);
            }
            else navigation.Controls.Add(Ui.Button("Appearance",EpubSettings));
            tool = Ui.Select(isPdf ? Tools : new[]{"Highlight","Underline","Strike","Quotation"}); tool.Width=114;
            color = Ui.Select(Colors); color.Width=75;
            var annotation = Ui.Row(tool,color,Ui.Button("Apply mark",TextAnnotation),Ui.Button("Add note",AddPageNote),
                Ui.Button("Bookmark",Bookmark),Ui.Button("Sidebar",ToggleSidebar));
            pageNumber.ValueChanged += (s,e) => { if (!syncing && currentPage > 0) Navigate((int)pageNumber.Value); };
            layout.SelectedIndexChanged += (s,e) => { turns=layout.SelectedIndex+1; Render(); };
            tool.SelectedIndexChanged += (s,e) => {
                if (isPdf) foreach (PageCanvas canvas in stage.Controls.OfType<FlowLayoutPanel>().SelectMany(f => f.Controls.OfType<PageCanvas>()))
                    canvas.Mode = MarkType;
            };

            stage = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Surface, AutoScroll = true };
            side = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Paper, Padding = new Padding(7) };
            items = Ui.List(); items.DisplayMember="Name";
            tabs = Ui.Select(new[]{"Annotations",isPdf ? "Pages" : "Contents","Find text"});
            tabs.Dock = DockStyle.Top; tabs.AccessibleName = "Reader sidebar tab";
            filter = Ui.TextBox("",125); filter.AccessibleName = "Reader sidebar search";
            find = Ui.Button("Find",FindText,true);
            var searchBody = Ui.Row(filter,find);
            var tools = Ui.Row(Ui.Button("Open",Jump),Ui.Button("Copy to Notes",CopyEntry),
                Ui.Button("Delete",DeleteEntry), Ui.Button("Export",Export));
            tools.Dock=DockStyle.Bottom;
            side.Controls.Add(items); side.Controls.Add(searchBody); side.Controls.Add(tabs); side.Controls.Add(tools);
            tabs.SelectedIndexChanged += (s,e) => { searchToken++; filter.Text=""; RefreshSidebar(); };
            filter.TextChanged += (s,e) => { if (tabs.SelectedIndex == 0) RefreshSidebar(); };
            filter.KeyDown += (s,e) => { if (e.KeyCode==Keys.Enter && tabs.SelectedIndex==2) { e.SuppressKeyPress=true; FindText(); } };
            items.DoubleClick += (s,e) => Jump();
            split = Ui.Columns(74);
            split.Controls.Add(stage,0,0); split.Controls.Add(side,1,0);
            Controls.Add(split); Controls.Add(annotation); Controls.Add(navigation); Controls.Add(top);
            resizeTimer = new System.Windows.Forms.Timer { Interval=180 };
            resizeTimer.Tick += (s,e) => { resizeTimer.Stop(); if (isPdf && currentPage > 0) Render(); };
            stage.SizeChanged += (s,e) => { if (isPdf && currentPage>0 && !closed) { resizeTimer.Stop(); resizeTimer.Start(); } };
            RefreshSidebar();
        }
        private string MarkType { get { return (tool.SelectedItem as string ?? "Highlight").ToLowerInvariant() == "freehand" ? "draw" :
            (tool.SelectedItem as string ?? "Highlight").ToLowerInvariant() == "quotation" ? "quote" : (tool.SelectedItem as string ?? "Highlight").ToLowerInvariant(); } }
        private string MarkColor { get { return (color.SelectedItem as string ?? "Gold").ToLowerInvariant(); } }
        internal async void Open()
        {
            try
            {
                string path = store.BookPath(book);
                if (isPdf)
                {
                    parent.Report("Opening PDF…");
                    string password = null;
                    while (true)
                    {
                        try { pdf=await PdfEngine.Open(path,password); break; }
                        catch (COMException error)
                        {
                            if (closed || (error.HResult != unchecked((int)0x8007052B) && error.HResult != unchecked((int)0x80070056))) throw;
                        }
                        password=Ui.Ask(parent,"Protected PDF","Enter the PDF password","",false,true);
                        if (password == null) { exit(); return; }
                    }
                    if (closed) { pdf.Dispose(); return; }
                    book.pages=pdf.Count;
                }
                else
                {
                    epub=await Task.Run(() => Epub.Load(path));
                    if (closed) return;
                    book.pages=epub.Chapters.Count;
                    var pref = book.epubPrefs;
                    if (pref!=null)
                    {
                        size=PrefInt(pref,"size",17,11,40); epubMargin=PrefInt(pref,"margin",29,12,110);
                        epubLine=PrefInt(pref,"line",1,1,3);
                        object value;
                        if (pref.TryGetValue("theme",out value) && value is string) epubTheme=(string)value;
                        if (pref.TryGetValue("font",out value) && (Object.Equals(value,"sans") || Object.Equals(value,"Segoe UI"))) epubFont="Segoe UI";
                    }
                }
                if (book.pages < 1) throw new InvalidDataException("This document has no pages.");
                syncing=true; pageNumber.Maximum=book.pages; syncing=false;
                pageCount.Text="/ " + book.pages;
                book.last=Store.Now; readingSince=readingSave=Store.Now;
                Navigate(requestedPage>0 ? requestedPage : book.page);
                RefreshSidebar();
                parent.Report(isPdf && !pdf.CanSearch ? "Opened PDF. Text search needs a Windows OCR language." : "Opened " + book.title);
            }
            catch (Exception error)
            {
                if (!closed) { stage.Controls.Add(Ui.Label("Could not open this book. " + error.Message)); parent.Report("Reader error."); }
            }
        }
        private static int PrefInt(Dictionary<string,object> values,string name,int fallback,int min,int max)
        {
            object value; int number;
            return values.TryGetValue(name,out value) && Int32.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),out number) ?
                Math.Min(max,Math.Max(min,number)) : fallback;
        }
        private void Zoom(int amount)
        {
            zoom=Math.Max(45,Math.Min(250,zoom+amount)); zoomText.Text=zoom+"%"; Render();
        }
        private void ToggleSidebar()
        {
            side.Visible=!side.Visible; split.ColumnStyles[0].Width = side.Visible ? 74 : 100;
        }
        private void Navigate(int page)
        {
            if (book.pages < 1 || (isPdf ? pdf==null : epub==null)) return;
            currentPage=Math.Min(book.pages,Math.Max(1,page)); book.page=currentPage;
            syncing=true; pageNumber.Value=currentPage; syncing=false;
            RememberPage(currentPage);
            if (isPdf && turns==2 && currentPage<book.pages) RememberPage(currentPage+1);
            Save(); Render();
        }
        private ReadRecord ReadingRecord()
        {
            var record=store.Data.reading.FirstOrDefault(r => r.id==book.id && r.date==Store.Today);
            if (record==null) { record=new ReadRecord {id=book.id,date=Store.Today}; store.Data.reading.Add(record); }
            return record;
        }
        private void RememberPage(int page)
        {
            if (!book.visited.Contains(page)) book.visited.Add(page);
            book.progress=Math.Min(100,(int)Math.Round(book.visited.Count*100.0/book.pages));
            ReadRecord record=ReadingRecord();
            if (!record.pages.Contains(page)) record.pages.Add(page);
        }
        private void Save()
        {
            try { store.Save(); } catch (Exception error) { parent.Report("Could not save reading progress: " + error.Message); }
        }
        internal void CountReadingTime()
        {
            if (closed || readingSince==0) return;
            long now=Store.Now;
            if (parent.WindowState==FormWindowState.Minimized || Form.ActiveForm!=parent) readingSince=now;
            if (now-readingSince>=15000)
            {
                int seconds=(int)((now-readingSince)/1000);
                ReadingRecord().seconds+=seconds;
                readingSince+=seconds*1000;
                if (now-readingSave>=15000) { readingSave=now; Save(); }
            }
        }
        private async void Render()
        {
            if (closed || currentPage==0) return;
            int rev=++version, page=currentPage;
            while (stage.Controls.Count>0) stage.Controls[0].Dispose();
            readingText=null;
            if (!isPdf)
            {
                var readingFont = new Font(epubFont,size);
                var text = new RichTextBox { Dock=DockStyle.Fill, ReadOnly=true, DetectUrls=false, BorderStyle=BorderStyle.None,
                    Font=readingFont, BackColor=epubTheme=="dark" ? Color.FromArgb(34,43,36) : epubTheme=="sepia" ? Color.FromArgb(241,225,192) : Color.FromArgb(255,253,246),
                    ForeColor=epubTheme=="dark" ? Ui.Inverse : Ui.Forest, AccessibleName="Chapter text" };
                var jacket = new Panel { Dock=DockStyle.Fill, Padding=new Padding(epubMargin,17,epubMargin,17), BackColor=text.BackColor };
                text.Disposed += (s,e) => readingFont.Dispose();
                jacket.Controls.Add(text); stage.Controls.Add(jacket); readingText=text;
                try
                {
                    string content;
                    if (!textCache.TryGetValue(page,out content)) content=await Task.Run(() => epub.Text(page-1));
                    if (closed || version!=rev) return;
                    textCache[page]=content;
                    text.Text=epubLine>1 ? content.Replace("\n\n",epubLine==3 ? "\n\n\n\n" : "\n\n\n") : content;
                    PaintEpubMarks();
                }
                catch (Exception error) { if (!closed && version==rev) text.Text=error.Message; }
                return;
            }
            var pageHost = new FlowLayoutPanel { AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink, FlowDirection=FlowDirection.LeftToRight,
                WrapContents=false, BackColor=Ui.Surface, Location=new Point(11,11), Padding=new Padding(2,2,10,14) };
            stage.AutoScrollPosition=Point.Empty; stage.Controls.Add(pageHost);
            int width=Math.Max(145,((stage.ClientSize.Width-47)/turns)*zoom/100);
            try
            {
                for (int n=page;n<=Math.Min(book.pages,page+turns-1);n++)
                {
                    var rendered=await pdf.Page(n,Math.Max(1000,width),true);
                    if (closed || version!=rev) { rendered.Dispose(); return; }
                    textCache[n]=rendered.Text ?? "";
                    var canvas = new PageCanvas(n,rendered,width,book,MarkType,SaveMark);
                    pageHost.Controls.Add(canvas);
                }
            }
            catch (Exception error)
            {
                if (!closed && version==rev) pageHost.Controls.Add(Ui.Label("Page render failed: " + error.Message));
            }
        }
        private void PaintEpubMarks()
        {
            if (readingText==null) return;
            int start=readingText.SelectionStart, len=readingText.SelectionLength;
            readingText.SelectAll();
            readingText.SelectionBackColor=readingText.BackColor;
            using (var normal=new Font(epubFont,size))
            {
                readingText.SelectionFont=normal;
                foreach (var a in book.ann.Where(a => a.page==currentPage && !String.IsNullOrEmpty(a.text) &&
                    (a.type=="highlight" || a.type=="quote" || a.type=="underline" || a.type=="strike")))
                {
                    int i=readingText.Text.IndexOf(a.text,StringComparison.InvariantCultureIgnoreCase);
                    if (i<0) continue;
                    readingText.Select(i,a.text.Length);
                    if (a.type=="underline" || a.type=="strike")
                    {
                        using (var font=new Font(normal,a.type=="underline" ? FontStyle.Underline : FontStyle.Strikeout))
                            readingText.SelectionFont=font;
                    }
                    else readingText.SelectionBackColor=MarkShade(a.color);
                }
            }
            readingText.Select(Math.Min(start,readingText.TextLength),len);
        }
        private void TextAnnotation()
        {
            if (currentPage==0) return;
            if (isPdf) { parent.Report("Drag over the PDF page to add a " + MarkType + " mark."); return; }
            if (readingText==null || String.IsNullOrWhiteSpace(readingText.SelectedText)) { parent.Report("Select text in the chapter first."); return; }
            SaveMark(new Annotation {page=currentPage,type=MarkType,color=MarkColor,text=readingText.SelectedText.Trim()});
            PaintEpubMarks();
        }
        private void AddPageNote()
        {
            if (currentPage==0) return;
            string text=Ui.Ask(parent,"Page note","Note","",true);
            if (!String.IsNullOrWhiteSpace(text)) SaveMark(new Annotation {page=currentPage,type="note",color=MarkColor,text=text});
        }
        private void Bookmark()
        {
            if (currentPage==0) return;
            Annotation mark=book.ann.FirstOrDefault(a => a.page==currentPage && a.type=="bookmark");
            if (mark!=null) { book.ann.Remove(mark); Save(); RefreshSidebar(); parent.Report("Bookmark removed."); }
            else SaveMark(new Annotation {page=currentPage,type="bookmark",color=MarkColor});
        }
        private void SaveMark(Annotation annotation)
        {
            annotation.color=MarkColor;
            book.ann.Insert(0,annotation);
            Save(); RefreshSidebar(); parent.Report("Annotation saved.");
        }
        private void Export()
        {
            using (var dialog=new SaveFileDialog { FileName="StudySpace-annotations.md",Filter="Markdown|*.md" })
            {
                if (dialog.ShowDialog(parent)!=DialogResult.OK) return;
                try
                {
                    string content="# "+book.title+"\r\n\r\n"+String.Join("\r\n\r\n",book.ann.Select(a=>"## "+a.type+" · "+a.page+"\r\n\r\n"+a.text));
                    File.WriteAllText(dialog.FileName,content,Store.Utf8); parent.Report("Annotations exported.");
                }
                catch (Exception error) { parent.Report(error.Message); }
            }
        }
        private void Jump() { var item=items.SelectedItem as ReaderEntry; if (item!=null) Navigate(item.Page); }
        private void CopyEntry()
        {
            var item=items.SelectedItem as ReaderEntry;
            if (item==null || item.Annotation==null || String.IsNullOrWhiteSpace(item.Annotation.text)) return;
            copy((item.Annotation.type=="note" ? "" : "> ")+item.Annotation.text,item.Page);
        }
        private void DeleteEntry()
        {
            var item=items.SelectedItem as ReaderEntry;
            if (item==null || item.Annotation==null || !Ui.Confirm(parent,"Delete this annotation?")) return;
            book.ann.Remove(item.Annotation); Save(); RefreshSidebar();
            if (isPdf) foreach (var canvas in stage.Controls.OfType<FlowLayoutPanel>().SelectMany(f=>f.Controls.OfType<PageCanvas>())) canvas.Invalidate();
            else PaintEpubMarks();
        }
        private void RefreshSidebar()
        {
            int tab=tabs.SelectedIndex;
            find.Visible=tab==2; filter.Visible=tab!=1;
            items.BeginUpdate();
            items.Items.Clear();
            if (tab==0)
            {
                foreach (var a in book.ann)
                {
                    string label=a.type+" · "+a.page+"  "+(a.text ?? "");
                    if (label.IndexOf(filter.Text,StringComparison.CurrentCultureIgnoreCase)<0) continue;
                    items.Items.Add(new ReaderEntry {Annotation=a,Page=a.page,Name=label.Replace("\r","").Replace("\n"," ")});
                }
            }
            else if (tab==1 && currentPage>0)
                for (int i=1;i<=book.pages;i++) items.Items.Add(new ReaderEntry {Page=i,Name=isPdf ? "Page "+i : epub.Chapters[i-1].Title});
            else if (tab==2) items.Items.AddRange(results.Cast<object>().ToArray());
            items.EndUpdate();
        }
        private async void FindText()
        {
            if (currentPage==0 || String.IsNullOrWhiteSpace(filter.Text)) return;
            if (isPdf && !pdf.CanSearch) { parent.Report("PDF search requires a Windows OCR language."); return; }
            int token=++searchToken; string query=filter.Text.Trim(); results.Clear(); RefreshSidebar();
            try
            {
                for (int page=1;page<=book.pages;page++)
                {
                    if (closed || token!=searchToken) return;
                    string text;
                    if (!textCache.TryGetValue(page,out text))
                    {
                        if (isPdf) { using (var scanned=await pdf.Page(page,1050,true,false)) text=scanned.Text ?? ""; }
                        else { int index=page-1; text=await Task.Run(() => epub.Text(index)); }
                    }
                    if (closed || token!=searchToken) return;
                    textCache[page]=text;
                    int hit=text.IndexOf(query,StringComparison.CurrentCultureIgnoreCase);
                    if (hit<0) continue;
                    int start=Math.Max(0,hit-22);
                    results.Add(new ReaderEntry { Page=page, Name=page+" · "+text.Substring(start,Math.Min(text.Length-start,query.Length+60)).Replace("\r"," ").Replace("\n"," ") });
                    if (results.Count>=150) break;
                }
                if (!closed && token==searchToken) { RefreshSidebar(); parent.Report(results.Count+" pages or chapters matched."); }
            }
            catch (Exception error) { if (!closed && token==searchToken) parent.Report("Search could not finish: "+error.Message); }
        }
        private void EpubSettings()
        {
            using (var options=new Sheet("Reading appearance"))
            {
                var number=Ui.Number(size,11,40); var margin=Ui.Number(epubMargin,12,110); var spacing=Ui.Number(epubLine,1,3);
                var font=Ui.Select(new[]{"Serif","Sans serif"},epubFont=="Georgia" ? 0 : 1);
                string[] themes={"paper","sepia","dark"};
                var theme=Ui.Select(new[]{"Light","Sepia","Dark"},Math.Max(0,Array.IndexOf(themes,epubTheme)));
                options.Field("Font size",number); options.Field("Margins",margin); options.Field("Paragraph spacing",spacing);
                options.Field("Reading font",font); options.Field("Theme",theme);
                if (options.ShowDialog(parent)!=DialogResult.OK) return;
                size=(int)number.Value; epubMargin=(int)margin.Value; epubLine=(int)spacing.Value;
                epubTheme=themes[theme.SelectedIndex]; epubFont=font.SelectedIndex==0 ? "Georgia" : "Segoe UI";
                book.epubPrefs=new Dictionary<string,object> {{"size",size},{"margin",epubMargin},{"line",epubLine},{"font",epubFont},{"theme",epubTheme}};
                Save(); Render();
            }
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys)
        {
            if (keys==Keys.Escape && parent.ReaderFullscreen) { parent.FullReader(false); return true; }
            return base.ProcessCmdKey(ref msg,keys);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !closed)
            {
                closed=true; version++; searchToken++;
                long time=Store.Now-readingSince;
                if (readingSince>0 && time>=1000 && time<16000) { ReadingRecord().seconds+=(int)(time/1000); Save(); }
                resizeTimer.Stop(); resizeTimer.Dispose();
                if (parent.ReaderFullscreen && !parent.IsDisposed) parent.FullReader(false);
                if (pdf!=null) pdf.Dispose();
            }
            base.Dispose(disposing);
        }
        private sealed class ReaderEntry
        {
            public string Name { get; set; }
            internal int Page;
            internal Annotation Annotation;
        }
        private static Color MarkShade(string color)
        {
            return color=="sage" ? Color.FromArgb(150,198,130) : color=="blue" ? Color.FromArgb(131,175,228) :
                color=="rose" ? Color.FromArgb(230,151,164) : Color.FromArgb(238,204,94);
        }
        private sealed class PageCanvas : Control
        {
            private readonly PdfEngine.Result rendered;
            private readonly Book book;
            private readonly int page;
            private readonly Action<Annotation> mark;
            private Point start, end;
            private bool dragging;
            private List<float[]> points;
            internal string Mode;
            internal PageCanvas(int number,PdfEngine.Result result,int width,Book source,string mode,Action<Annotation> save)
            {
                page=number; rendered=result; book=source; mark=save; Mode=mode;
                DoubleBuffered=true; BackColor=Color.White; Margin=new Padding(0,0,9,10);
                Size=new Size(width,Math.Max(1,(int)Math.Round(width*result.Bitmap.Height/(double)result.Bitmap.Width)));
                Cursor=Cursors.Cross; AccessibleName="PDF page "+page;
            }
            private RectangleF DragRectangle()
            {
                return RectangleF.FromLTRB(Math.Min(start.X,end.X)/(float)Width,Math.Min(start.Y,end.Y)/(float)Height,
                    Math.Max(start.X,end.X)/(float)Width,Math.Max(start.Y,end.Y)/(float)Height);
            }
            private Point Restrict(Point p) { return new Point(Math.Max(0,Math.Min(Width-1,p.X)),Math.Max(0,Math.Min(Height-1,p.Y))); }
            private float[] PointAt(Point p) { return new[] {p.X/(float)Width,p.Y/(float)Height}; }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button!=MouseButtons.Left) return;
                Capture=true; dragging=true; start=end=Restrict(e.Location); points=new List<float[]> {PointAt(start)}; Invalidate();
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!dragging) return;
                end=Restrict(e.Location);
                if (Mode=="draw") points.Add(PointAt(end));
                Invalidate();
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (!dragging) return;
                dragging=false; Capture=false; end=Restrict(e.Location);
                var range=DragRectangle();
                if (Mode=="draw")
                {
                    if (points.Count>=2) mark(new Annotation {type="draw",page=page,points=points});
                }
                else if (range.Width*Width>=4 && range.Height*Height>=3)
                {
                    var words=rendered.Words.Where(w=>RectangleF.Intersect(w.Bounds,range).Width>w.Bounds.Width*.18 &&
                        RectangleF.Intersect(w.Bounds,range).Height>w.Bounds.Height*.6).ToArray();
                    var rectangles=words.Length==0 ? new[]{range} : words.Select(w=>w.Bounds).ToArray();
                    mark(new Annotation {type=Mode,page=page,text=String.Join(" ",words.Select(w=>w.Text)),
                        rects=rectangles.Select(r=>new [] {r.X,r.Y,r.Width,r.Height}).ToList()});
                }
                Invalidate();
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(rendered.Bitmap,ClientRectangle);
                foreach (var a in book.ann.Where(a=>a.page==page))
                {
                    Color shade=MarkShade(a.color);
                    if (a.rects!=null)
                        using (var brush=new SolidBrush(Color.FromArgb(116,shade)))
                        using (var pen=new Pen(shade,2))
                            foreach (var r in a.rects.Where(r=>r!=null && r.Length==4))
                            {
                                var box=new RectangleF(r[0]*Width,r[1]*Height,r[2]*Width,r[3]*Height);
                                if (a.type=="underline") e.Graphics.DrawLine(pen,box.Left,box.Bottom,box.Right,box.Bottom);
                                else if (a.type=="strike") e.Graphics.DrawLine(pen,box.Left,box.Top+box.Height/2,box.Right,box.Top+box.Height/2);
                                else if (box.Width>=0 && box.Height>=0) e.Graphics.FillRectangle(brush,box);
                            }
                    if (a.points!=null) DrawPoints(e.Graphics,a.points,shade);
                }
                if (dragging && Mode=="draw") DrawPoints(e.Graphics,points,Color.Goldenrod);
                else if (dragging)
                {
                    RectangleF drag=DragRectangle();
                    using (var selection=new SolidBrush(Color.FromArgb(100,100,143,176)))
                        e.Graphics.FillRectangle(selection,drag.X*Width,drag.Y*Height,drag.Width*Width,drag.Height*Height);
                }
            }
            private void DrawPoints(Graphics g,List<float[]> source,Color shade)
            {
                var data=source.Where(p=>p!=null && p.Length>=2).Select(p=>new PointF(p[0]*Width,p[1]*Height)).ToArray();
                if (data.Length<=1) return;
                using (var pen=new Pen(shade,2)) g.DrawLines(pen,data);
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing) rendered.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
