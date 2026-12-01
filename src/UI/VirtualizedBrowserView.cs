using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CorelExplorer.Models;
using CorelExplorer.Services;

namespace CorelExplorer.UI
{
    public sealed class GridRowSlice
    {
        public FileEntry[] Items { get; set; }
        public double TileSize { get; set; }
        public bool IsHistoryMode { get; set; }
    }

    public sealed class VirtualizedBrowserView : Grid
    {
        public static readonly DependencyProperty BrowserHostProperty =
            DependencyProperty.RegisterAttached(
                "BrowserHost",
                typeof(VirtualizedBrowserView),
                typeof(VirtualizedBrowserView),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        // FrameworkElementFactory.SetValue rejects Visual-derived values directly; WeakReference is non-Visual and works pre-attach.
        public static readonly DependencyProperty HostRefProperty =
            DependencyProperty.RegisterAttached(
                "HostRef",
                typeof(WeakReference),
                typeof(VirtualizedBrowserView),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        private readonly ThumbnailService _thumbService;
        private readonly ListBox _listBox;
        private readonly DataTemplate _gridRowTemplate;
        private readonly DataTemplate _listRowTemplate;
        private readonly DispatcherTimer _resizeDebounce;

        private List<FileEntry> _entries = new List<FileEntry>();
        private bool _isGridMode = true;
        private bool _isHistoryMode;
        private double _tileSize = 104;
        private int _lastComputedColumns = -1;
        private CancellationToken _activeThumbToken = CancellationToken.None;

        public Func<FileEntry, ContextMenu> ContextMenuFactory { get; set; }

        public event Action<FileEntry, MouseButtonEventArgs> ItemClicked;
        public event Action<FileEntry> ItemDoubleClicked;
        public event Action<FileEntry> ItemDragStarted;
        public event Action EmptyAreaClicked;

        public VirtualizedBrowserView(ThumbnailService thumbService)
        {
            _thumbService = thumbService;
            SetValue(BrowserHostProperty, this);
            Background = ThemeResources.BgCanvas;

            _listBox = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };

            VirtualizingStackPanel.SetIsVirtualizing(_listBox, true);
            VirtualizingStackPanel.SetVirtualizationMode(_listBox, VirtualizationMode.Recycling);
            VirtualizingStackPanel.SetScrollUnit(_listBox, ScrollUnit.Item);
            ScrollViewer.SetCanContentScroll(_listBox, true);
            ScrollViewer.SetHorizontalScrollBarVisibility(_listBox, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_listBox, ScrollBarVisibility.Auto);

            // Transparent ListBoxItem container so our recycled cards/rows manage hover/selection visuals cleanly
            Style itemStyle = new Style(typeof(ListBoxItem));
            itemStyle.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, Brushes.Transparent));
            itemStyle.Setters.Add(new Setter(ListBoxItem.BorderThicknessProperty, new Thickness(0)));
            itemStyle.Setters.Add(new Setter(ListBoxItem.PaddingProperty, new Thickness(0)));
            itemStyle.Setters.Add(new Setter(ListBoxItem.MarginProperty, new Thickness(0)));
            itemStyle.Setters.Add(new Setter(ListBoxItem.FocusableProperty, false));
            itemStyle.Setters.Add(new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));

            ControlTemplate emptyItemTemplate = new ControlTemplate(typeof(ListBoxItem));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            emptyItemTemplate.VisualTree = cp;
            itemStyle.Setters.Add(new Setter(ListBoxItem.TemplateProperty, emptyItemTemplate));
            _listBox.ItemContainerStyle = itemStyle;

            _listBox.MouseLeftButtonDown += (s, e) =>
            {
                DependencyObject src = e.OriginalSource as DependencyObject;
                if (src != null && !IsInsideItemControl(src))
                {
                    Action h = EmptyAreaClicked;
                    if (h != null) h();
                }
            };

            WeakReference hostRef = new WeakReference(this);

            _gridRowTemplate = new DataTemplate(typeof(GridRowSlice));
            FrameworkElementFactory gridFactory = new FrameworkElementFactory(typeof(RecycledGridRow));
            gridFactory.SetValue(HostRefProperty, hostRef);
            _gridRowTemplate.VisualTree = gridFactory;
            _gridRowTemplate.Seal();

            _listRowTemplate = new DataTemplate(typeof(FileEntry));
            FrameworkElementFactory listFactory = new FrameworkElementFactory(typeof(RecycledListRow));
            listFactory.SetValue(HostRefProperty, hostRef);
            _listRowTemplate.VisualTree = listFactory;
            _listRowTemplate.Seal();

            _listBox.ItemTemplate = _gridRowTemplate;
            Children.Add(_listBox);

            _resizeDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
            _resizeDebounce.Tick += (s, e) =>
            {
                _resizeDebounce.Stop();
                if (_isGridMode && _entries.Count > 0)
                {
                    int cols = ComputeColumnCount();
                    if (cols != _lastComputedColumns)
                    {
                        BindGridSlices();
                    }
                }
            };

            SizeChanged += (s, e) =>
            {
                if (_isGridMode && Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 2)
                {
                    _resizeDebounce.Stop();
                    _resizeDebounce.Start();
                }
            };
        }

        private static bool IsInsideItemControl(DependencyObject dep)
        {
            while (dep != null)
            {
                if (dep is RecycledGridCard || dep is RecycledListRow)
                {
                    return true;
                }
                dep = VisualTreeHelper.GetParent(dep);
            }
            return false;
        }

        public bool IsHistoryMode
        {
            get { return _isHistoryMode; }
        }

        public double TileSize
        {
            get { return _tileSize; }
        }

        public void SetItems(List<FileEntry> entries, bool isGridMode, double tileSize, bool isHistoryMode, CancellationToken thumbToken, bool scrollToTop)
        {
            _entries = entries ?? new List<FileEntry>();
            _isGridMode = isGridMode;
            _tileSize = tileSize;
            _isHistoryMode = isHistoryMode;
            _activeThumbToken = thumbToken;

            if (_isGridMode)
            {
                _listBox.ItemTemplate = _gridRowTemplate;
                BindGridSlices();
            }
            else
            {
                _listBox.ItemTemplate = _listRowTemplate;
                _listBox.ItemsSource = null;
                _listBox.ItemsSource = _entries;
            }

            if (scrollToTop && _listBox.Items.Count > 0)
            {
                _listBox.ScrollIntoView(_listBox.Items[0]);
            }
        }

        public void SetViewSettings(bool isGridMode, double tileSize)
        {
            bool modeChanged = _isGridMode != isGridMode;
            _isGridMode = isGridMode;
            _tileSize = tileSize;

            if (modeChanged)
            {
                _listBox.ItemsSource = null;
                _listBox.ItemTemplate = _isGridMode ? _gridRowTemplate : _listRowTemplate;
            }

            if (_isGridMode)
            {
                BindGridSlices();
            }
            else if (modeChanged)
            {
                _listBox.ItemsSource = _entries;
            }
        }

        private int ComputeColumnCount()
        {
            double width = ActualWidth;
            if (width <= 20) width = 320;
            double cardFootprint = Math.Max(74, _tileSize + 8) + 6;
            return Math.Max(1, (int)Math.Floor((width - 20) / cardFootprint));
        }

        private void BindGridSlices()
        {
            int cols = ComputeColumnCount();
            _lastComputedColumns = cols;

            if (_entries.Count == 0)
            {
                _listBox.ItemsSource = null;
                return;
            }

            int rowCount = (_entries.Count + cols - 1) / cols;
            List<GridRowSlice> slices = new List<GridRowSlice>(rowCount);
            for (int r = 0; r < rowCount; r++)
            {
                int start = r * cols;
                int len = Math.Min(cols, _entries.Count - start);
                FileEntry[] sliceItems = new FileEntry[len];
                for (int c = 0; c < len; c++)
                {
                    sliceItems[c] = _entries[start + c];
                }
                slices.Add(new GridRowSlice
                {
                    Items = sliceItems,
                    TileSize = _tileSize,
                    IsHistoryMode = _isHistoryMode
                });
            }

            _listBox.ItemsSource = slices;
        }

        internal static VirtualizedBrowserView FindHost(DependencyObject element)
        {
            if (element == null) return null;

            WeakReference wr = element.GetValue(HostRefProperty) as WeakReference;
            if (wr != null)
            {
                VirtualizedBrowserView fromRef = wr.Target as VirtualizedBrowserView;
                if (fromRef != null) return fromRef;
            }

            VirtualizedBrowserView direct = element.GetValue(BrowserHostProperty) as VirtualizedBrowserView;
            if (direct != null) return direct;

            DependencyObject current = element;
            while (current != null)
            {
                VirtualizedBrowserView found = current as VirtualizedBrowserView;
                if (found != null) return found;

                DependencyObject parent = null;
                try { parent = VisualTreeHelper.GetParent(current); } catch { }
                if (parent == null)
                {
                    try { parent = LogicalTreeHelper.GetParent(current); } catch { }
                }
                current = parent;
            }
            return null;
        }

        internal void VerifyDetachedTemplateHostResolution(FileEntry folderEntry)
        {
            DependencyObject listVisual = _listRowTemplate.LoadContent();
            RecycledListRow listRow = listVisual as RecycledListRow;
            if (listRow == null)
            {
                throw new InvalidOperationException("ListRowTemplate did not produce RecycledListRow.");
            }
            listRow.DataContext = folderEntry;
            if (!ReferenceEquals(FindHost(listRow), this))
            {
                throw new InvalidOperationException("Detached RecycledListRow failed to resolve BrowserHost.");
            }

            DependencyObject gridVisual = _gridRowTemplate.LoadContent();
            RecycledGridRow gridRow = gridVisual as RecycledGridRow;
            if (gridRow == null)
            {
                throw new InvalidOperationException("GridRowTemplate did not produce RecycledGridRow.");
            }
            gridRow.DataContext = new GridRowSlice
            {
                Items = new[] { folderEntry },
                TileSize = 104,
                IsHistoryMode = false
            };
            if (!ReferenceEquals(FindHost(gridRow), this))
            {
                throw new InvalidOperationException("Detached RecycledGridRow failed to resolve BrowserHost.");
            }
        }

        internal void NotifyItemClicked(FileEntry entry, MouseButtonEventArgs e)
        {
            Action<FileEntry, MouseButtonEventArgs> h = ItemClicked;
            if (h != null && entry != null) h(entry, e);
        }

        internal void NotifyItemDoubleClicked(FileEntry entry)
        {
            Action<FileEntry> h = ItemDoubleClicked;
            if (h != null && entry != null) h(entry);
        }

        internal void NotifyItemDragStarted(FileEntry entry)
        {
            Action<FileEntry> h = ItemDragStarted;
            if (h != null && entry != null) h(entry);
        }

        internal ContextMenu CreateContextMenu(FileEntry entry)
        {
            Func<FileEntry, ContextMenu> factory = ContextMenuFactory;
            return factory != null && entry != null ? factory(entry) : null;
        }

        internal void RequestThumbnailForEntry(FileEntry entry)
        {
            if (entry == null || entry.IsDirectory || !entry.ExistsOnDisk || entry.Thumbnail != null)
            {
                return;
            }

            int targetPx = _isGridMode
                ? (int)Math.Max(96, Math.Min(256, _tileSize * 1.35))
                : 48;

            CancellationToken ct = _activeThumbToken;
            _thumbService.RequestThumbnailAsync(entry.FullPath, entry.LastWriteTimeUtcTicks, targetPx, ct).ContinueWith(t =>
            {
                if (ct.IsCancellationRequested || t.Status != TaskStatus.RanToCompletion) return;
                PreviewPayload payload = t.Result;
                if (payload != null && payload.Image != null)
                {
                    entry.Thumbnail = payload.Image;
                    if (string.IsNullOrEmpty(entry.DimensionsText) && !string.IsNullOrEmpty(payload.DimensionsText))
                    {
                        entry.DimensionsText = payload.DimensionsText;
                    }
                }
            });
        }
    }

    internal sealed class RecycledGridRow : StackPanel
    {
        private readonly List<RecycledGridCard> _cardPool = new List<RecycledGridCard>();

        public RecycledGridRow()
        {
            Orientation = Orientation.Horizontal;
            HorizontalAlignment = HorizontalAlignment.Left;
            DataContextChanged += OnRowDataContextChanged;
            Loaded += (s, e) => EnsureHostAndRefresh();
        }

        private void OnRowDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            BindSlice(e.NewValue as GridRowSlice);
        }

        private void EnsureHostAndRefresh()
        {
            GridRowSlice slice = DataContext as GridRowSlice;
            if (slice != null)
            {
                BindSlice(slice);
            }
        }

        private void BindSlice(GridRowSlice slice)
        {
            if (slice == null || slice.Items == null)
            {
                for (int i = 0; i < _cardPool.Count; i++)
                {
                    _cardPool[i].Bind(null, 104, false, null);
                    _cardPool[i].Visibility = Visibility.Collapsed;
                }
                return;
            }

            VirtualizedBrowserView host = VirtualizedBrowserView.FindHost(this);
            int needed = slice.Items.Length;

            while (_cardPool.Count < needed)
            {
                RecycledGridCard card = new RecycledGridCard();
                _cardPool.Add(card);
                Children.Add(card);
            }

            for (int i = 0; i < _cardPool.Count; i++)
            {
                if (i < needed)
                {
                    _cardPool[i].Visibility = Visibility.Visible;
                    _cardPool[i].Bind(slice.Items[i], slice.TileSize, slice.IsHistoryMode, host);
                }
                else
                {
                    _cardPool[i].Bind(null, slice.TileSize, slice.IsHistoryMode, null);
                    _cardPool[i].Visibility = Visibility.Collapsed;
                }
            }
        }
    }

    internal sealed class RecycledGridCard : Border
    {
        private readonly Border _thumbBox;
        private readonly Image _thumbImage;
        private readonly System.Windows.Shapes.Path _fallbackIcon;
        private readonly Border _pill;
        private readonly TextBlock _pillText;
        private readonly Border _histBadge;
        private readonly TextBlock _histBadgeText;
        private readonly Border _selectionDot;
        private readonly TextBlock _nameText;
        private readonly TextBlock _histTimeText;

        private FileEntry _entry;
        private VirtualizedBrowserView _host;
        private Point _dragStart;
        private bool _mouseDown;

        public RecycledGridCard()
        {
            Margin = new Thickness(3);
            Padding = new Thickness(4);
            CornerRadius = new CornerRadius(5);
            BorderThickness = new Thickness(1);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;

            StackPanel stack = new StackPanel();

            _thumbBox = new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };

            Grid thumbGrid = new Grid();
            _thumbImage = new Image
            {
                Stretch = Stretch.Uniform,
                Margin = new Thickness(3),
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_thumbImage, BitmapScalingMode.HighQuality);
            thumbGrid.Children.Add(_thumbImage);

            _fallbackIcon = new System.Windows.Shapes.Path
            {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            thumbGrid.Children.Add(_fallbackIcon);

            _pill = new Border
            {
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4, 1, 4, 1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 4, 4),
                Opacity = 0.94
            };
            _pillText = new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 8.5,
                FontWeight = FontWeights.Bold
            };
            _pill.Child = _pillText;
            thumbGrid.Children.Add(_pill);

            _histBadge = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(205, 24, 24, 27)),
                BorderBrush = ThemeResources.BorderStrong,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4, 1, 4, 1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(4, 4, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _histBadgeText = new TextBlock
            {
                FontSize = 8.5,
                FontWeight = FontWeights.SemiBold
            };
            _histBadge.Child = _histBadgeText;
            thumbGrid.Children.Add(_histBadge);

            _selectionDot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = ThemeResources.AccentBlue,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 4, 0),
                Visibility = Visibility.Collapsed
            };
            thumbGrid.Children.Add(_selectionDot);

            _thumbBox.Child = thumbGrid;
            stack.Children.Add(_thumbBox);

            _nameText = new TextBlock
            {
                FontSize = 11,
                Margin = new Thickness(1, 4, 1, 0),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 30
            };
            stack.Children.Add(_nameText);

            _histTimeText = new TextBlock
            {
                Foreground = ThemeResources.TextMuted,
                FontSize = 9.5,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0),
                Visibility = Visibility.Collapsed
            };
            stack.Children.Add(_histTimeText);

            Child = stack;

            MouseEnter += (s, e) => UpdateVisualState(true);
            MouseLeave += (s, e) => UpdateVisualState(false);
            Loaded += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_entry != null && !_entry.IsDirectory && _entry.ExistsOnDisk && _entry.Thumbnail == null && host != null)
                {
                    host.RequestThumbnailForEntry(_entry);
                }
            };

            MouseLeftButtonDown += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_entry == null || host == null) return;
                _mouseDown = true;
                _dragStart = e.GetPosition(null);

                if (e.ClickCount >= 2)
                {
                    _mouseDown = false;
                    e.Handled = true;
                    host.NotifyItemDoubleClicked(_entry);
                    return;
                }
                e.Handled = true;
                host.NotifyItemClicked(_entry, e);
            };

            MouseLeftButtonUp += (s, e) => { _mouseDown = false; };

            MouseRightButtonDown += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_entry == null || host == null) return;
                if (!_entry.IsSelected)
                {
                    host.NotifyItemClicked(_entry, e);
                }
            };

            MouseRightButtonUp += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_entry == null || host == null) return;
                ContextMenu cm = host.CreateContextMenu(_entry);
                if (cm != null)
                {
                    cm.PlacementTarget = this;
                    cm.IsOpen = true;
                    e.Handled = true;
                }
            };

            MouseMove += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_mouseDown && e.LeftButton == MouseButtonState.Pressed && _entry != null && host != null)
                {
                    Point cur = e.GetPosition(null);
                    if (Math.Abs(cur.X - _dragStart.X) > SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(cur.Y - _dragStart.Y) > SystemParameters.MinimumVerticalDragDistance)
                    {
                        _mouseDown = false;
                        host.NotifyItemDragStarted(_entry);
                    }
                }
            };
        }

        private VirtualizedBrowserView ResolveHost()
        {
            if (_host == null)
            {
                _host = VirtualizedBrowserView.FindHost(this);
            }
            return _host;
        }

        public void Bind(FileEntry entry, double tileSize, bool isHistoryMode, VirtualizedBrowserView host)
        {
            if (_entry != null)
            {
                _entry.PropertyChanged -= OnEntryPropertyChanged;
            }

            _entry = entry;
            _host = host;

            if (entry == null)
            {
                return;
            }

            _entry.PropertyChanged += OnEntryPropertyChanged;

            Width = Math.Max(74, tileSize + 8);
            _thumbBox.Height = Math.Max(54, tileSize * 0.72);

            double iconSize = Math.Max(24, Math.Min(42, tileSize * 0.34));
            _fallbackIcon.Width = iconSize;
            _fallbackIcon.Height = iconSize;
            _fallbackIcon.Data = Geometry.Parse(entry.IsDirectory ? ThemeResources.IconFolder : ThemeResources.IconFile);
            _fallbackIcon.Fill = entry.IsDirectory
                ? ThemeResources.GoldStar
                : ThemeResources.BrushFromHex(entry.BadgeColorHex, ThemeResources.TextSecondary);

            _pill.Background = ThemeResources.BrushFromHex(entry.BadgeColorHex);
            _pillText.Text = entry.BadgeText;

            _nameText.Text = entry.Name;
            _nameText.Foreground = entry.ExistsOnDisk ? ThemeResources.TextPrimary : ThemeResources.DangerRed;
            ToolTip = entry.FullPath;

            if (isHistoryMode && !string.IsNullOrEmpty(entry.HistoryAction))
            {
                _histBadge.Visibility = Visibility.Visible;
                _histBadgeText.Text = entry.IsHistoryPinned ? "★ " + entry.HistoryAction : entry.HistoryAction;
                _histBadgeText.Foreground = entry.IsHistoryPinned ? ThemeResources.GoldStar : ThemeResources.TextPrimary;
            }
            else
            {
                _histBadge.Visibility = Visibility.Collapsed;
            }

            if (isHistoryMode && entry.HistoryTimestamp.HasValue)
            {
                _histTimeText.Text = SidebarPanel.FormatRelativeTime(entry.HistoryTimestamp.Value);
                _histTimeText.Visibility = Visibility.Visible;
            }
            else
            {
                _histTimeText.Visibility = Visibility.Collapsed;
            }

            UpdateThumbnailDisplay();
            UpdateVisualState(IsMouseOver);

            if (!entry.IsDirectory && entry.ExistsOnDisk && entry.Thumbnail == null && host != null)
            {
                host.RequestThumbnailForEntry(entry);
            }
        }

        private void OnEntryPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "Thumbnail")
            {
                Dispatcher.BeginInvoke(new Action(UpdateThumbnailDisplay));
            }
            else if (e.PropertyName == "IsSelected")
            {
                UpdateVisualState(IsMouseOver);
            }
        }

        private void UpdateThumbnailDisplay()
        {
            if (_entry == null) return;
            bool hasThumb = _entry.Thumbnail != null;
            _thumbImage.Source = _entry.Thumbnail;
            _thumbImage.Visibility = hasThumb ? Visibility.Visible : Visibility.Collapsed;
            _fallbackIcon.Visibility = hasThumb ? Visibility.Collapsed : Visibility.Visible;

            if (_entry.IsDirectory || !hasThumb)
            {
                _thumbBox.Background = ThemeResources.BgHeader;
            }
            else
            {
                _thumbBox.Background = ThumbnailService.NeedsLightPaperBackdrop(_entry.Extension)
                    ? (Brush)ThemeResources.PaperLight
                    : ThemeResources.CheckerboardBrush;
            }
        }

        private void UpdateVisualState(bool isHover)
        {
            if (_entry != null && _entry.IsSelected)
            {
                Background = ThemeResources.BgSelected;
                BorderBrush = ThemeResources.AccentBlue;
                _selectionDot.Visibility = Visibility.Visible;
            }
            else if (isHover)
            {
                Background = ThemeResources.BgCardHover;
                BorderBrush = ThemeResources.BorderStrong;
                _selectionDot.Visibility = Visibility.Collapsed;
            }
            else
            {
                Background = ThemeResources.BgCard;
                BorderBrush = ThemeResources.BorderSubtle;
                _selectionDot.Visibility = Visibility.Collapsed;
            }
        }
    }

    internal sealed class RecycledListRow : Border
    {
        private readonly Border _thumbBox;
        private readonly Image _thumbImage;
        private readonly System.Windows.Shapes.Path _fallbackIcon;
        private readonly TextBlock _nameText;
        private readonly TextBlock _dirText;
        private readonly Border _pill;
        private readonly TextBlock _pillText;
        private readonly TextBlock _sizeText;
        private readonly TextBlock _dateText;

        private FileEntry _entry;
        private VirtualizedBrowserView _host;
        private Point _dragStart;
        private bool _mouseDown;

        public RecycledListRow()
        {
            Margin = new Thickness(3, 1, 3, 1);
            Padding = new Thickness(6, 4, 6, 4);
            CornerRadius = new CornerRadius(4);
            BorderThickness = new Thickness(1);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });

            _thumbBox = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(3),
                ClipToBounds = true,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid miniGrid = new Grid();
            _thumbImage = new Image
            {
                Stretch = Stretch.Uniform,
                Visibility = Visibility.Collapsed
            };
            _fallbackIcon = new System.Windows.Shapes.Path
            {
                Width = 14,
                Height = 14,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            miniGrid.Children.Add(_thumbImage);
            miniGrid.Children.Add(_fallbackIcon);
            _thumbBox.Child = miniGrid;
            Grid.SetColumn(_thumbBox, 0);
            row.Children.Add(_thumbBox);

            StackPanel nameCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 6, 0) };
            _nameText = new TextBlock
            {
                FontSize = 11.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _dirText = new TextBlock
            {
                Foreground = ThemeResources.TextMuted,
                FontSize = 9.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Visibility = Visibility.Collapsed
            };
            nameCol.Children.Add(_nameText);
            nameCol.Children.Add(_dirText);
            Grid.SetColumn(nameCol, 1);
            row.Children.Add(nameCol);

            _pill = new Border
            {
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4, 1, 4, 1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _pillText = new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 9,
                FontWeight = FontWeights.Bold
            };
            _pill.Child = _pillText;
            Grid.SetColumn(_pill, 2);
            row.Children.Add(_pill);

            _sizeText = new TextBlock
            {
                Foreground = ThemeResources.TextSecondary,
                FontSize = 10.5,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(_sizeText, 3);
            row.Children.Add(_sizeText);

            _dateText = new TextBlock
            {
                Foreground = ThemeResources.TextMuted,
                FontSize = 10.5,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_dateText, 4);
            row.Children.Add(_dateText);

            Child = row;
            DataContextChanged += OnRowDataContextChanged;

            MouseEnter += (s, e) => UpdateVisualState(true);
            MouseLeave += (s, e) => UpdateVisualState(false);
            Loaded += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_entry != null && host != null)
                {
                    ApplyHistoryDirectoryUi(host.IsHistoryMode);
                    if (!_entry.IsDirectory && _entry.ExistsOnDisk && _entry.Thumbnail == null)
                    {
                        host.RequestThumbnailForEntry(_entry);
                    }
                }
            };

            MouseLeftButtonDown += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_entry == null || host == null) return;
                _mouseDown = true;
                _dragStart = e.GetPosition(null);

                if (e.ClickCount >= 2)
                {
                    _mouseDown = false;
                    e.Handled = true;
                    host.NotifyItemDoubleClicked(_entry);
                    return;
                }
                e.Handled = true;
                host.NotifyItemClicked(_entry, e);
            };

            MouseLeftButtonUp += (s, e) => { _mouseDown = false; };

            MouseRightButtonDown += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_entry == null || host == null) return;
                if (!_entry.IsSelected)
                {
                    host.NotifyItemClicked(_entry, e);
                }
            };

            MouseRightButtonUp += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_entry == null || host == null) return;
                ContextMenu cm = host.CreateContextMenu(_entry);
                if (cm != null)
                {
                    cm.PlacementTarget = this;
                    cm.IsOpen = true;
                    e.Handled = true;
                }
            };

            MouseMove += (s, e) =>
            {
                VirtualizedBrowserView host = ResolveHost();
                if (_mouseDown && e.LeftButton == MouseButtonState.Pressed && _entry != null && host != null)
                {
                    Point cur = e.GetPosition(null);
                    if (Math.Abs(cur.X - _dragStart.X) > SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(cur.Y - _dragStart.Y) > SystemParameters.MinimumVerticalDragDistance)
                    {
                        _mouseDown = false;
                        host.NotifyItemDragStarted(_entry);
                    }
                }
            };
        }

        private VirtualizedBrowserView ResolveHost()
        {
            if (_host == null)
            {
                _host = VirtualizedBrowserView.FindHost(this);
            }
            return _host;
        }

        private void ApplyHistoryDirectoryUi(bool isHistory)
        {
            if (_entry == null) return;
            if (isHistory && !string.IsNullOrEmpty(_entry.DirectoryPath))
            {
                _dirText.Text = _entry.DirectoryPath;
                _dirText.Visibility = Visibility.Visible;
            }
            else
            {
                _dirText.Visibility = Visibility.Collapsed;
            }

            _sizeText.Text = (isHistory && !string.IsNullOrEmpty(_entry.HistoryAction))
                ? _entry.HistoryAction
                : _entry.FormattedSize;

            _dateText.Text = (isHistory && _entry.HistoryTimestamp.HasValue)
                ? _entry.HistoryTimestamp.Value.ToString("dd/MM HH:mm")
                : _entry.FormattedDate;
        }

        private void OnRowDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_entry != null)
            {
                _entry.PropertyChanged -= OnEntryPropertyChanged;
            }

            _entry = e.NewValue as FileEntry;
            _host = VirtualizedBrowserView.FindHost(this);

            if (_entry == null)
            {
                return;
            }

            _entry.PropertyChanged += OnEntryPropertyChanged;
            bool isHistory = _host != null && _host.IsHistoryMode;

            _fallbackIcon.Data = Geometry.Parse(_entry.IsDirectory ? ThemeResources.IconFolder : ThemeResources.IconFile);
            _fallbackIcon.Fill = _entry.IsDirectory
                ? ThemeResources.GoldStar
                : ThemeResources.BrushFromHex(_entry.BadgeColorHex, ThemeResources.TextSecondary);

            _nameText.Text = _entry.Name;
            _nameText.Foreground = _entry.ExistsOnDisk ? ThemeResources.TextPrimary : ThemeResources.DangerRed;
            ToolTip = _entry.FullPath;

            _pill.Background = ThemeResources.BrushFromHex(_entry.BadgeColorHex);
            _pillText.Text = _entry.BadgeText;
            ApplyHistoryDirectoryUi(isHistory);

            UpdateThumbnailDisplay();
            UpdateVisualState(IsMouseOver);

            if (!_entry.IsDirectory && _entry.ExistsOnDisk && _entry.Thumbnail == null && _host != null)
            {
                _host.RequestThumbnailForEntry(_entry);
            }
        }

        private void OnEntryPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "Thumbnail")
            {
                Dispatcher.BeginInvoke(new Action(UpdateThumbnailDisplay));
            }
            else if (e.PropertyName == "IsSelected")
            {
                UpdateVisualState(IsMouseOver);
            }
        }

        private void UpdateThumbnailDisplay()
        {
            if (_entry == null) return;
            bool hasThumb = _entry.Thumbnail != null;
            _thumbImage.Source = _entry.Thumbnail;
            _thumbImage.Visibility = hasThumb ? Visibility.Visible : Visibility.Collapsed;
            _fallbackIcon.Visibility = hasThumb ? Visibility.Collapsed : Visibility.Visible;

            if (_entry.IsDirectory || !hasThumb)
            {
                _thumbBox.Background = ThemeResources.BgHeader;
            }
            else
            {
                _thumbBox.Background = ThumbnailService.NeedsLightPaperBackdrop(_entry.Extension)
                    ? (Brush)ThemeResources.PaperLight
                    : ThemeResources.CheckerboardBrush;
            }
        }

        private void UpdateVisualState(bool isHover)
        {
            if (_entry != null && _entry.IsSelected)
            {
                Background = ThemeResources.BgSelected;
                BorderBrush = ThemeResources.AccentBlue;
            }
            else if (isHover)
            {
                Background = ThemeResources.BgCardHover;
                BorderBrush = ThemeResources.BorderStrong;
            }
            else
            {
                Background = Brushes.Transparent;
                BorderBrush = Brushes.Transparent;
            }
        }
    }
}
