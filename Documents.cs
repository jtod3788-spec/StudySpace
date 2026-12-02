using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace StudySpace
{
    internal sealed class Epub
    {
        internal sealed class Chapter
        {
            internal string Path, Title;
            public override string ToString() { return Title; }
        }
        internal string Title;
        internal readonly List<Chapter> Chapters = new List<Chapter>();
        private readonly string file;
        private Epub(string file) { this.file = file; }
        internal static Epub Load(string file)
        {
            var book = new Epub(file);
            using (ZipArchive zip = ZipFile.OpenRead(file))
            {
                var container = Xml(Read(zip,"META-INF/container.xml"));
                string package = container.Descendants().First(e => e.Name.LocalName == "rootfile").Attribute("full-path").Value;
                var opf = Xml(Read(zip,package));
                XElement title = opf.Descendants().FirstOrDefault(e => e.Name.LocalName == "title");
                if (title != null) book.Title = title.Value.Trim();
                var manifest = opf.Descendants().Where(e => e.Name.LocalName=="item" && e.Attribute("id")!=null && e.Attribute("href")!=null)
                    .ToDictionary(e => (string)e.Attribute("id"),e => Resolve(package,(string)e.Attribute("href")));
                foreach (XElement item in opf.Descendants().Where(e => e.Name.LocalName=="itemref"))
                {
                    string chapter, id = (string)item.Attribute("idref");
                    if (id == null || !manifest.TryGetValue(id,out chapter)) continue;
                    book.Chapters.Add(new Chapter{Path=chapter,Title="Chapter " + (book.Chapters.Count+1)});
                }
                if (book.Chapters.Count == 0) throw new InvalidDataException("This EPUB contains no readable chapters.");
                var toc = opf.Descendants().FirstOrDefault(e => e.Name.LocalName=="item" && ((string)e.Attribute("properties") ?? "").Split(' ').Contains("nav"));
                if (toc != null && toc.Attribute("href") != null)
                {
                    string from = Resolve(package,(string)toc.Attribute("href"));
                    try
                    {
                        foreach (XElement link in Xml(Read(zip,from)).Descendants().Where(e => e.Name.LocalName=="a" && e.Attribute("href")!=null))
                        {
                            string path = Resolve(from,(string)link.Attribute("href"));
                            Chapter target = book.Chapters.FirstOrDefault(c => c.Path==path);
                            if (target != null && !String.IsNullOrWhiteSpace(link.Value)) target.Title = link.Value.Trim();
                        }
                    }
                    catch (InvalidDataException) {} catch (XmlException) {} catch (UriFormatException) {}
                }
                else
                {
                    var ncx = opf.Descendants().FirstOrDefault(e => e.Name.LocalName=="item" && (string)e.Attribute("media-type")=="application/x-dtbncx+xml");
                    if (ncx != null && ncx.Attribute("href") != null)
                    {
                        string from = Resolve(package,(string)ncx.Attribute("href"));
                        try
                        {
                            foreach (XElement nav in Xml(Read(zip,from)).Descendants().Where(e => e.Name.LocalName=="navPoint"))
                            {
                                var link = nav.Elements().FirstOrDefault(e => e.Name.LocalName=="content");
                                var label = nav.Elements().FirstOrDefault(e => e.Name.LocalName=="navLabel");
                                if (link == null || label == null || link.Attribute("src")==null) continue;
                                string target = Resolve(from,(string)link.Attribute("src"));
                                var chapter = book.Chapters.FirstOrDefault(c => c.Path==target);
                                if (chapter != null && !String.IsNullOrWhiteSpace(label.Value)) chapter.Title=label.Value.Trim();
                            }
                        }
                        catch (InvalidDataException) {} catch (XmlException) {} catch (UriFormatException) {}
                    }
                }
            }
            return book;
        }
        internal string Text(int index)
        {
            using (ZipArchive zip = ZipFile.OpenRead(file))
            {
                string html = Read(zip,Chapters[index].Path);
                html = Regex.Replace(html,@"<(script|style|head|svg)\b[^>]*>.*?</\1\s*>","",RegexOptions.IgnoreCase|RegexOptions.Singleline);
                html = Regex.Replace(html,@"<br\s*/?>","\n",RegexOptions.IgnoreCase);
                html = Regex.Replace(html,@"</(?:h[1-6]|p|section|div|li|blockquote|pre|article)\s*>","\n\n",RegexOptions.IgnoreCase);
                html = Regex.Replace(html,@"<li\b[^>]*>","• ",RegexOptions.IgnoreCase);
                html = WebUtility.HtmlDecode(Regex.Replace(html,@"<[^>]+>",""));
                html = Regex.Replace(html,@"[\t \r]+"," ");
                html = Regex.Replace(html,@"\n\s*\n","\n\n");
                return html.Trim();
            }
        }
        private static string Read(ZipArchive zip,string path)
        {
            ZipArchiveEntry entry = zip.GetEntry(path);
            if (entry == null || entry.Length > 24*1024*1024) throw new InvalidDataException("An EPUB resource is missing or too large.");
            using (var reader = new StreamReader(entry.Open())) return reader.ReadToEnd();
        }
        private static XDocument Xml(string value)
        {
            using (var reader = XmlReader.Create(new StringReader(value), new XmlReaderSettings { DtdProcessing=DtdProcessing.Ignore,
                XmlResolver=null, MaxCharactersInDocument=24*1024*1024 })) return XDocument.Load(reader);
        }
        private static string Resolve(string from,string value)
        {
            string link = value.Split('#','?')[0];
            if (link.Length == 0) return from;
            var result = new List<string>();
            foreach (string part in (from.Substring(0,from.LastIndexOf('/')+1) + Uri.UnescapeDataString(link)).Split('/'))
            {
                if (part == ".." && result.Count > 0) result.RemoveAt(result.Count-1);
                else if (part.Length > 0 && part != ".." && part != ".") result.Add(part);
            }
            return String.Join("/",result);
        }
    }
    internal sealed class PdfEngine : IDisposable
    {
        private readonly FileStream source;
        private readonly IRandomAccessStream access;
        private readonly PdfDocument pdf;
        private readonly OcrEngine ocr;
        internal int Count { get { return (int)pdf.PageCount; } }
        internal bool CanSearch { get { return ocr != null; } }
        private PdfEngine(FileStream source,IRandomAccessStream access,PdfDocument pdf)
        {
            this.source=source; this.access=access; this.pdf=pdf;
            try { ocr=OcrEngine.TryCreateFromUserProfileLanguages(); } catch (Exception) { ocr=null; }
        }
        internal static async Task<PdfEngine> Open(string path,string password)
        {
            FileStream source=File.OpenRead(path);
            IRandomAccessStream access=source.AsRandomAccessStream();
            try
            {
                PdfDocument pdf = await (String.IsNullOrEmpty(password) ? PdfDocument.LoadFromStreamAsync(access).AsTask() :
                    PdfDocument.LoadFromStreamAsync(access,password).AsTask()).ConfigureAwait(false);
                return new PdfEngine(source,access,pdf);
            }
            catch { access.Dispose(); source.Dispose(); throw; }
        }
        internal sealed class Result : IDisposable
        {
            internal Bitmap Bitmap;
            internal string Text;
            internal List<Word> Words = new List<Word>();
            public void Dispose() { if (Bitmap != null) Bitmap.Dispose(); }
        }
        internal sealed class Word
        {
            internal string Text;
            internal RectangleF Bounds;
        }
        internal async Task<Result> Page(int number,int width,bool scan,bool image=true)
        {
            var result = new Result();
            using (var page = pdf.GetPage((uint)(number-1)))
            using (var stream = new InMemoryRandomAccessStream())
            {
                int height = (int)Math.Ceiling(width * page.Size.Height / page.Size.Width);
                double scale = Math.Min(1,3400.0 / Math.Max(width,height));
                await page.RenderToStreamAsync(stream,new PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(1,width*scale) }).AsTask().ConfigureAwait(false);
                if (scan && ocr != null)
                {
                    stream.Seek(0);
                    var decoder = await BitmapDecoder.CreateAsync(stream).AsTask().ConfigureAwait(false);
                    if (Math.Max(decoder.PixelWidth,decoder.PixelHeight) <= OcrEngine.MaxImageDimension)
                    {
                        using (var b = await decoder.GetSoftwareBitmapAsync().AsTask().ConfigureAwait(false))
                        {
                            OcrResult recognized = await ocr.RecognizeAsync(b).AsTask().ConfigureAwait(false);
                            result.Text=recognized.Text;
                            foreach (var line in recognized.Lines)
                                foreach (var word in line.Words)
                                {
                                    var r = word.BoundingRect;
                                    result.Words.Add(new Word { Text=word.Text,Bounds=new RectangleF((float)(r.X/decoder.PixelWidth),(float)(r.Y/decoder.PixelHeight),
                                        (float)(r.Width/decoder.PixelWidth),(float)(r.Height/decoder.PixelHeight)) });
                                }
                        }
                    }
                }
                if (image)
                {
                    stream.Seek(0);
                    using (Stream bytes = stream.AsStreamForRead())
                    using (var bitmap = System.Drawing.Image.FromStream(bytes))
                        result.Bitmap = new Bitmap(bitmap);
                }
            }
            return result;
        }
        public void Dispose() { access.Dispose(); source.Dispose(); }
    }
}
