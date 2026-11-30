using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CorelExplorer.Services
{
    public sealed class PreviewPayload
    {
        public ImageSource Image { get; set; }
        public string DimensionsText { get; set; }
        public string SourceKind { get; set; }
    }

    public sealed class ThumbnailService : IDisposable
    {
        private const int MaxCacheEntries = 450;
        private const int WorkerCount = 3;

        private sealed class CacheNode
        {
            public string Key;
            public PreviewPayload Payload;
        }

        private sealed class WorkItem
        {
            public string FullPath;
            public long LastWriteUtcTicks;
            public int TargetSize;
            public long Generation;
            public CancellationToken CancellationToken;
            public TaskCompletionSource<PreviewPayload> Tcs;
        }

        private readonly object _cacheSync = new object();
        private readonly Dictionary<string, LinkedListNode<CacheNode>> _cacheMap = new Dictionary<string, LinkedListNode<CacheNode>>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<CacheNode> _cacheOrder = new LinkedList<CacheNode>();

        private readonly object _queueSync = new object();
        private readonly Stack<WorkItem> _stack = new Stack<WorkItem>();
        private readonly List<Thread> _workers = new List<Thread>();
        private long _currentGeneration;
        private bool _disposed;

        public ThumbnailService()
        {
            for (int i = 0; i < WorkerCount; i++)
            {
                Thread t = new Thread(WorkerLoop);
                t.Name = "CorelExplorer.ThumbWorker." + i;
                t.IsBackground = true;
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                _workers.Add(t);
            }
        }

        public static bool NeedsLightPaperBackdrop(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return false;
            return string.Equals(ext, ".cdr", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".cdt", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".ai", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".eps", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".cmx", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".wmf", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".emf", StringComparison.OrdinalIgnoreCase);
        }

        public void CancelPendingFolderWork()
        {
            Interlocked.Increment(ref _currentGeneration);
            lock (_queueSync)
            {
                while (_stack.Count > 0)
                {
                    WorkItem item = _stack.Pop();
                    item.Tcs.TrySetResult(null);
                }
            }
        }

        public Task<PreviewPayload> RequestThumbnailAsync(string fullPath, int targetSize, CancellationToken ct)
        {
            return RequestThumbnailAsync(fullPath, 0, targetSize, ct);
        }

        public Task<PreviewPayload> RequestThumbnailAsync(string fullPath, long lastWriteUtcTicks, int targetSize, CancellationToken ct)
        {
            if (_disposed || string.IsNullOrWhiteSpace(fullPath) || ct.IsCancellationRequested)
            {
                return Task.FromResult<PreviewPayload>(null);
            }

            int bucket = GetSizeBucket(targetSize);
            string cacheKey = BuildCacheKey(fullPath, lastWriteUtcTicks, bucket);
            PreviewPayload cached = TryGetFromCache(cacheKey);
            if (cached != null)
            {
                return Task.FromResult(cached);
            }

            TaskCompletionSource<PreviewPayload> tcs = new TaskCompletionSource<PreviewPayload>();
            WorkItem work = new WorkItem
            {
                FullPath = fullPath,
                LastWriteUtcTicks = lastWriteUtcTicks,
                TargetSize = bucket,
                Generation = Interlocked.Read(ref _currentGeneration),
                CancellationToken = ct,
                Tcs = tcs
            };

            lock (_queueSync)
            {
                if (_disposed)
                {
                    tcs.TrySetResult(null);
                    return tcs.Task;
                }
                _stack.Push(work);
                Monitor.Pulse(_queueSync);
            }

            return tcs.Task;
        }

        public Task<PreviewPayload> RequestHighResPreviewAsync(string fullPath, int maxSize, CancellationToken ct)
        {
            if (_disposed || string.IsNullOrWhiteSpace(fullPath) || ct.IsCancellationRequested)
            {
                return Task.FromResult<PreviewPayload>(null);
            }

            TaskCompletionSource<PreviewPayload> tcs = new TaskCompletionSource<PreviewPayload>();
            Thread t = new Thread(() =>
            {
                try
                {
                    if (ct.IsCancellationRequested || _disposed)
                    {
                        tcs.TrySetResult(null);
                        return;
                    }
                    PreviewPayload payload = ExtractPreview(fullPath, maxSize);
                    tcs.TrySetResult(payload);
                }
                catch
                {
                    tcs.TrySetResult(null);
                }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            return tcs.Task;
        }

        private void WorkerLoop()
        {
            while (true)
            {
                WorkItem item = null;
                lock (_queueSync)
                {
                    while (!_disposed && _stack.Count == 0)
                    {
                        Monitor.Wait(_queueSync);
                    }
                    if (_disposed)
                    {
                        return;
                    }
                    item = _stack.Pop();
                }

                if (item == null)
                {
                    continue;
                }

                if (item.CancellationToken.IsCancellationRequested ||
                    item.Generation != Interlocked.Read(ref _currentGeneration))
                {
                    item.Tcs.TrySetResult(null);
                    continue;
                }

                try
                {
                    string cacheKey = BuildCacheKey(item.FullPath, item.LastWriteUtcTicks, item.TargetSize);
                    PreviewPayload cached = TryGetFromCache(cacheKey);
                    if (cached != null)
                    {
                        item.Tcs.TrySetResult(cached);
                        continue;
                    }

                    PreviewPayload extracted = ExtractPreview(item.FullPath, item.TargetSize);
                    if (extracted != null && extracted.Image != null)
                    {
                        PutInCache(cacheKey, extracted);
                    }
                    item.Tcs.TrySetResult(extracted);
                }
                catch
                {
                    item.Tcs.TrySetResult(null);
                }
            }
        }

        private PreviewPayload ExtractPreview(string fullPath, int targetSize)
        {
            if (!File.Exists(fullPath) || Directory.Exists(fullPath))
            {
                return null;
            }

            string ext = (Path.GetExtension(fullPath) ?? string.Empty).ToLowerInvariant();

            if (ext == ".cdr" || ext == ".cdt")
            {
                PreviewPayload cdr = TryExtractCdrEmbeddedPreview(fullPath, targetSize);
                if (cdr != null && cdr.Image != null)
                {
                    return cdr;
                }
            }

            if (IsWicRasterExtension(ext))
            {
                PreviewPayload raster = TryDecodeRasterFromMemory(fullPath, targetSize);
                if (raster != null && raster.Image != null)
                {
                    return raster;
                }
            }

            PreviewPayload shell = TryExtractViaShell(fullPath, ext, targetSize);
            if (shell != null && shell.Image != null)
            {
                return shell;
            }

            return null;
        }

        private static bool IsWicRasterExtension(string ext)
        {
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" ||
                   ext == ".bmp" || ext == ".gif" || ext == ".tif" ||
                   ext == ".tiff" || ext == ".ico";
        }

        private static PreviewPayload TryExtractCdrEmbeddedPreview(string fullPath, int targetSize)
        {
            try
            {
                using (FileStream fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length < 22)
                    {
                        return null;
                    }

                    byte[] header = new byte[2];
                    int read = fs.Read(header, 0, 2);
                    if (read < 2 || header[0] != 0x50 || header[1] != 0x4B)
                    {
                        return null;
                    }
                    fs.Position = 0;

                    using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read, true))
                    {
                        ZipArchiveEntry thumbEntry = FindBestCdrThumbnailEntry(zip);
                        if (thumbEntry == null)
                        {
                            return null;
                        }

                        using (Stream entryStream = thumbEntry.Open())
                        using (MemoryStream ms = new MemoryStream())
                        {
                            entryStream.CopyTo(ms);
                            ms.Position = 0;

                            BitmapImage bmp = new BitmapImage();
                            bmp.BeginInit();
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.DecodePixelWidth = targetSize;
                            bmp.StreamSource = ms;
                            bmp.EndInit();
                            bmp.Freeze();

                            return new PreviewPayload
                            {
                                Image = bmp,
                                DimensionsText = "Miniatura CDR",
                                SourceKind = "CDR"
                            };
                        }
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static ZipArchiveEntry FindBestCdrThumbnailEntry(ZipArchive zip)
        {
            string[] preferred = new[]
            {
                "metadata/thumbnails/thumbnail.png",
                "previews/thumbnail.png",
                "metadata/thumbnails/page1.png",
                "previews/page1.png"
            };

            foreach (string candidate in preferred)
            {
                ZipArchiveEntry exact = zip.Entries.FirstOrDefault(
                    e => string.Equals(e.FullName.Replace('\\', '/'), candidate, StringComparison.OrdinalIgnoreCase) && e.Length > 0);
                if (exact != null)
                {
                    return exact;
                }
            }

            return zip.Entries.FirstOrDefault(e =>
            {
                string norm = e.FullName.Replace('\\', '/');
                return e.Length > 0 &&
                       (norm.StartsWith("metadata/thumbnails/", StringComparison.OrdinalIgnoreCase) ||
                        norm.StartsWith("previews/", StringComparison.OrdinalIgnoreCase)) &&
                       (norm.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                        norm.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                        norm.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase));
            });
        }

        private static PreviewPayload TryDecodeRasterFromMemory(string fullPath, int targetSize)
        {
            try
            {
                byte[] buffer;
                using (FileStream fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length == 0 || fs.Length > 64 * 1024 * 1024)
                    {
                        return null;
                    }
                    buffer = new byte[fs.Length];
                    int offset = 0;
                    while (offset < buffer.Length)
                    {
                        int n = fs.Read(buffer, offset, buffer.Length - offset);
                        if (n <= 0) break;
                        offset += n;
                    }
                }

                int naturalWidth = 0;
                int naturalHeight = 0;
                using (MemoryStream dimStream = new MemoryStream(buffer, false))
                {
                    BitmapDecoder decoder = BitmapDecoder.Create(dimStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (decoder.Frames.Count > 0)
                    {
                        naturalWidth = decoder.Frames[0].PixelWidth;
                        naturalHeight = decoder.Frames[0].PixelHeight;
                    }
                }

                using (MemoryStream ms = new MemoryStream(buffer, false))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    if (naturalWidth > 0 && naturalHeight > 0)
                    {
                        if (naturalWidth >= naturalHeight)
                        {
                            if (naturalWidth > targetSize) bmp.DecodePixelWidth = targetSize;
                        }
                        else
                        {
                            if (naturalHeight > targetSize) bmp.DecodePixelHeight = targetSize;
                        }
                    }
                    else
                    {
                        bmp.DecodePixelWidth = targetSize;
                    }
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();

                    string dims = (naturalWidth > 0 && naturalHeight > 0)
                        ? string.Format("{0} × {1} px", naturalWidth, naturalHeight)
                        : string.Empty;

                    return new PreviewPayload
                    {
                        Image = bmp,
                        DimensionsText = dims,
                        SourceKind = "Imagem"
                    };
                }
            }
            catch
            {
                return null;
            }
        }

        private static PreviewPayload TryExtractViaShell(string fullPath, string ext, int targetSize)
        {
            IShellItemImageFactory factory = null;
            IntPtr hBitmap = IntPtr.Zero;
            try
            {
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                int hr = SHCreateItemFromParsingName(fullPath, IntPtr.Zero, ref iid, out factory);
                if (hr != 0 || factory == null)
                {
                    return null;
                }

                NATIVE_SIZE size = new NATIVE_SIZE { cx = targetSize, cy = targetSize };
                hr = factory.GetImage(size, SIIGBF.SIIGBF_THUMBNAILONLY | SIIGBF.SIIGBF_BIGGERSIZEOK, out hBitmap);
                bool isThumbnail = hr == 0 && hBitmap != IntPtr.Zero;

                if (isThumbnail)
                {
                    BitmapSource thumb = ConvertAndValidateHBitmap(hBitmap);
                    if (thumb != null)
                    {
                        return new PreviewPayload
                        {
                            Image = thumb,
                            DimensionsText = "Miniatura",
                            SourceKind = "ShellThumb"
                        };
                    }
                }

                bool allowIconFallback = ext == ".lnk" || ext == ".exe" || ext == ".url";
                if (!allowIconFallback)
                {
                    return null;
                }

                if (hBitmap != IntPtr.Zero)
                {
                    DeleteObject(hBitmap);
                    hBitmap = IntPtr.Zero;
                }

                hr = factory.GetImage(size, SIIGBF.SIIGBF_RESIZETOFIT | SIIGBF.SIIGBF_BIGGERSIZEOK, out hBitmap);
                if (hr != 0 || hBitmap == IntPtr.Zero)
                {
                    return null;
                }

                BitmapSource iconSource = ConvertAndValidateHBitmap(hBitmap);
                if (iconSource == null)
                {
                    return null;
                }

                return new PreviewPayload
                {
                    Image = iconSource,
                    DimensionsText = "Atalho",
                    SourceKind = "ShellIcon"
                };
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hBitmap != IntPtr.Zero)
                {
                    DeleteObject(hBitmap);
                }
                if (factory != null)
                {
                    Marshal.ReleaseComObject(factory);
                }
            }
        }

        private static BitmapSource ConvertAndValidateHBitmap(IntPtr hBitmap)
        {
            BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            if (IsBitmapEffectivelyBlank(source))
            {
                return null;
            }

            source.Freeze();
            return source;
        }

        private static bool IsBitmapEffectivelyBlank(BitmapSource bmp)
        {
            try
            {
                if (bmp == null || bmp.PixelWidth <= 0 || bmp.PixelHeight <= 0)
                {
                    return true;
                }

                if (bmp.Format != PixelFormats.Bgra32 && bmp.Format != PixelFormats.Pbgra32)
                {
                    return false;
                }

                int w = bmp.PixelWidth;
                int h = bmp.PixelHeight;
                int stride = w * 4;
                byte[] pixels = new byte[h * stride];
                bmp.CopyPixels(pixels, stride, 0);

                int stepX = Math.Max(1, w / 16);
                int stepY = Math.Max(1, h / 16);
                for (int y = 0; y < h; y += stepY)
                {
                    int rowOffset = y * stride;
                    for (int x = 0; x < w; x += stepX)
                    {
                        byte alpha = pixels[rowOffset + x * 4 + 3];
                        if (alpha > 8)
                        {
                            return false;
                        }
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static int GetSizeBucket(int targetSize)
        {
            if (targetSize <= 96) return 96;
            if (targetSize <= 160) return 160;
            if (targetSize <= 256) return 256;
            return 512;
        }

        private static string BuildCacheKey(string fullPath, long utcTicks, int bucket)
        {
            return string.Format("{0}|{1}|{2}", fullPath, utcTicks, bucket);
        }

        private PreviewPayload TryGetFromCache(string key)
        {
            lock (_cacheSync)
            {
                LinkedListNode<CacheNode> node;
                if (_cacheMap.TryGetValue(key, out node))
                {
                    _cacheOrder.Remove(node);
                    _cacheOrder.AddFirst(node);
                    return node.Value.Payload;
                }
                return null;
            }
        }

        private void PutInCache(string key, PreviewPayload payload)
        {
            lock (_cacheSync)
            {
                LinkedListNode<CacheNode> existing;
                if (_cacheMap.TryGetValue(key, out existing))
                {
                    existing.Value.Payload = payload;
                    _cacheOrder.Remove(existing);
                    _cacheOrder.AddFirst(existing);
                    return;
                }

                LinkedListNode<CacheNode> node = new LinkedListNode<CacheNode>(new CacheNode
                {
                    Key = key,
                    Payload = payload
                });
                _cacheOrder.AddFirst(node);
                _cacheMap[key] = node;

                while (_cacheOrder.Count > MaxCacheEntries)
                {
                    LinkedListNode<CacheNode> last = _cacheOrder.Last;
                    if (last == null) break;
                    _cacheOrder.RemoveLast();
                    _cacheMap.Remove(last.Value.Key);
                }
            }
        }

        public void Dispose()
        {
            lock (_queueSync)
            {
                _disposed = true;
                while (_stack.Count > 0)
                {
                    WorkItem item = _stack.Pop();
                    item.Tcs.TrySetResult(null);
                }
                Monitor.PulseAll(_queueSync);
            }
        }

        #region Shell Interop

        [Flags]
        private enum SIIGBF
        {
            SIIGBF_RESIZETOFIT = 0x00,
            SIIGBF_BIGGERSIZEOK = 0x01,
            SIIGBF_MEMORYONLY = 0x02,
            SIIGBF_ICONONLY = 0x04,
            SIIGBF_THUMBNAILONLY = 0x08,
            SIIGBF_INCACHEONLY = 0x10
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NATIVE_SIZE
        {
            public int cx;
            public int cy;
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(NATIVE_SIZE size, SIIGBF flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            [In] ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr hObject);

        #endregion
    }
}
