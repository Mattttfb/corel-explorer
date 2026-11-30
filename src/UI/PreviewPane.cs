using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using CorelExplorer.Models;
using CorelExplorer.Services;

namespace CorelExplorer.UI
{
    public sealed class PreviewPane : Border
    {
        private readonly ThumbnailService _thumbnails;
        private readonly Border _frame;
        private readonly Image _previewImage;
        private readonly Border _fallbackBadgeBox;
        private readonly TextBlock _fallbackBadgeText;
        private readonly TextBlock _fileNameText;
        private readonly Border _formatPill;
        private readonly TextBlock _formatPillText;
        private readonly TextBlock _metaLineText;
        private readonly Button _btnImport;
        private readonly Button _btnCenter;
        private readonly Button _btnOpen;
        private readonly Button _btnReveal;
        private readonly Button _btnExpand;

        private FileEntry _currentEntry;
        private CancellationTokenSource _loadCts;

        public event Action<FileEntry> ImportRequested;
        public event Action<FileEntry> ImportCenteredRequested;
        public event Action<FileEntry> OpenRequested;
        public event Action<FileEntry> ExpandQuickLookRequested;

        public PreviewPane(ThumbnailService thumbnails)
        {
            _thumbnails = thumbnails;

            Background = ThemeResources.BgPanel;
            BorderBrush = ThemeResources.BorderSubtle;
            BorderThickness = new Thickness(0, 1, 0, 0);
            Padding = new Thickness(8, 7, 8, 7);

            Grid root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left: Square-ish Preview Thumbnail Frame
            _frame = new Border
            {
                Background = ThemeResources.BgHeader,
                BorderBrush = ThemeResources.BorderStrong,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                ClipToBounds = true,
                MinHeight = 96,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = "Clique para ampliar (Espaço)"
            };
            _frame.MouseLeftButtonUp += (s, e) =>
            {
                if (_currentEntry != null && !_currentEntry.IsDirectory)
                {
                    Action<FileEntry> h = ExpandQuickLookRequested;
                    if (h != null) h(_currentEntry);
                }
            };

            Grid previewHost = new Grid();
            _previewImage = new Image
            {
                Stretch = Stretch.Uniform,
                Margin = new Thickness(4)
            };
            RenderOptions.SetBitmapScalingMode(_previewImage, BitmapScalingMode.HighQuality);

            _fallbackBadgeBox = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 5, 10, 5),
                Visibility = Visibility.Collapsed
            };
            _fallbackBadgeText = new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 13,
                FontWeight = FontWeights.Bold
            };
            _fallbackBadgeBox.Child = _fallbackBadgeText;

            previewHost.Children.Add(_previewImage);
            previewHost.Children.Add(_fallbackBadgeBox);
            _frame.Child = previewHost;
            Grid.SetColumn(_frame, 0);
            root.Children.Add(_frame);

            // Right: Clean 4-row non-clipping metadata + uniform button grid
            Grid infoGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Name + Pill
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Meta
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Primary Import/Center
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Secondary Open/Folder/Expand

            // Row 0: Name + Format Pill
            Grid titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _fileNameText = new TextBlock
            {
                Text = "Selecione um arquivo",
                Foreground = ThemeResources.TextPrimary,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_fileNameText, 0);
            titleRow.Children.Add(_fileNameText);

            _formatPill = new Border
            {
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _formatPillText = new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold
            };
            _formatPill.Child = _formatPillText;
            Grid.SetColumn(_formatPill, 1);
            titleRow.Children.Add(_formatPill);

            Grid.SetRow(titleRow, 0);
            infoGrid.Children.Add(titleRow);

            // Row 1: Compact Single-line Metadata (full info + path in tooltip)
            _metaLineText = new TextBlock
            {
                Text = "Pressione Espaço para ampliar • Duplo clique para abrir/importar",
                Foreground = ThemeResources.TextSecondary,
                FontSize = 10.5,
                Margin = new Thickness(0, 3, 0, 7),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetRow(_metaLineText, 1);
            infoGrid.Children.Add(_metaLineText);

            // Row 2: Primary Buttons (2 equal columns)
            UniformGrid primaryRow = new UniformGrid
            {
                Columns = 2,
                Rows = 1,
                Margin = new Thickness(0, 0, 0, 5)
            };

            _btnImport = new Button
            {
                Content = "Importar",
                Style = (Style)ThemeResources.DarkResources["AccentButtonStyle"],
                Margin = new Thickness(0, 0, 3, 0),
                IsEnabled = false
            };
            _btnImport.Click += (s, e) =>
            {
                Action<FileEntry> h = ImportRequested;
                if (h != null && _currentEntry != null) h(_currentEntry);
            };

            _btnCenter = new Button
            {
                Content = "Centralizar",
                Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"],
                Margin = new Thickness(3, 0, 0, 0),
                IsEnabled = false,
                ToolTip = "Importar centralizado na página ativa"
            };
            _btnCenter.Click += (s, e) =>
            {
                Action<FileEntry> h = ImportCenteredRequested;
                if (h != null && _currentEntry != null) h(_currentEntry);
            };

            primaryRow.Children.Add(_btnImport);
            primaryRow.Children.Add(_btnCenter);
            Grid.SetRow(primaryRow, 2);
            infoGrid.Children.Add(primaryRow);

            // Row 3: Secondary Buttons (3 equal columns)
            UniformGrid secondaryRow = new UniformGrid
            {
                Columns = 3,
                Rows = 1
            };

            _btnOpen = new Button
            {
                Content = "Abrir",
                Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"],
                Margin = new Thickness(0, 0, 3, 0),
                IsEnabled = false
            };
            _btnOpen.Click += (s, e) =>
            {
                Action<FileEntry> h = OpenRequested;
                if (h != null && _currentEntry != null) h(_currentEntry);
            };

            _btnReveal = new Button
            {
                Content = "Pasta",
                Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"],
                Margin = new Thickness(2, 0, 2, 0),
                IsEnabled = false,
                ToolTip = "Mostrar no Windows Explorer"
            };
            _btnReveal.Click += (s, e) =>
            {
                if (_currentEntry != null) CorelBridge.RevealInWindowsExplorer(_currentEntry.FullPath);
            };

            _btnExpand = new Button
            {
                Content = "Ampliar",
                Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"],
                Margin = new Thickness(3, 0, 0, 0),
                IsEnabled = false,
                ToolTip = "Pré-visualização ampliada (Espaço)"
            };
            _btnExpand.Click += (s, e) =>
            {
                Action<FileEntry> h = ExpandQuickLookRequested;
                if (h != null && _currentEntry != null) h(_currentEntry);
            };

            secondaryRow.Children.Add(_btnOpen);
            secondaryRow.Children.Add(_btnReveal);
            secondaryRow.Children.Add(_btnExpand);
            Grid.SetRow(secondaryRow, 3);
            infoGrid.Children.Add(secondaryRow);

            Grid.SetColumn(infoGrid, 2);
            root.Children.Add(infoGrid);
            Child = root;
        }

        public void ShowEntry(FileEntry entry)
        {
            CancelPending();
            _currentEntry = entry;

            if (entry == null)
            {
                _frame.Background = ThemeResources.BgHeader;
                _previewImage.Source = null;
                _fallbackBadgeBox.Visibility = Visibility.Collapsed;
                _formatPill.Visibility = Visibility.Collapsed;
                _fileNameText.Text = "Selecione um arquivo";
                _fileNameText.ToolTip = null;
                _metaLineText.Text = "Pressione Espaço para ampliar • Duplo clique para abrir/importar";
                _metaLineText.ToolTip = null;
                SetButtonsEnabled(false, false);
                return;
            }

            _fileNameText.Text = entry.Name;
            _fileNameText.ToolTip = entry.FullPath;
            _formatPill.Background = ThemeResources.BrushFromHex(entry.BadgeColorHex);
            _formatPillText.Text = entry.BadgeText;
            _formatPill.Visibility = Visibility.Visible;

            if (entry.IsDirectory)
            {
                _frame.Background = ThemeResources.BgHeader;
                _previewImage.Source = null;
                _fallbackBadgeBox.Background = ThemeResources.BrushFromHex(entry.BadgeColorHex);
                _fallbackBadgeText.Text = "PASTA";
                _fallbackBadgeBox.Visibility = Visibility.Visible;
                _metaLineText.Text = "Pasta • " + entry.FormattedDate;
                _metaLineText.ToolTip = entry.FullPath;
                SetButtonsEnabled(false, true);
                return;
            }

            bool isImportable = FileSystemService.IsImportableGraphic(entry.Extension);
            SetButtonsEnabled(isImportable && entry.ExistsOnDisk, entry.ExistsOnDisk);
            UpdateMetadataLine(entry);

            if (entry.Thumbnail != null)
            {
                ApplyThumbnailVisual(entry, entry.Thumbnail);
            }
            else
            {
                _frame.Background = ThemeResources.BgHeader;
                _previewImage.Source = null;
                _fallbackBadgeBox.Background = ThemeResources.BrushFromHex(entry.BadgeColorHex);
                _fallbackBadgeText.Text = entry.BadgeText;
                _fallbackBadgeBox.Visibility = Visibility.Visible;
            }

            if (!entry.ExistsOnDisk)
            {
                return;
            }

            _loadCts = new CancellationTokenSource();
            CancellationToken ct = _loadCts.Token;
            _thumbnails.RequestHighResPreviewAsync(entry.FullPath, 440, ct).ContinueWith(t =>
            {
                if (ct.IsCancellationRequested) return;
                PreviewPayload payload = t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? t.Result : null;
                if (payload == null || payload.Image == null) return;

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ct.IsCancellationRequested || _currentEntry == null ||
                        !string.Equals(_currentEntry.FullPath, entry.FullPath, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    ApplyThumbnailVisual(entry, payload.Image);
                    if (!string.IsNullOrEmpty(payload.DimensionsText))
                    {
                        entry.DimensionsText = payload.DimensionsText;
                    }
                    UpdateMetadataLine(entry);
                }));
            });
        }

        private void ApplyThumbnailVisual(FileEntry entry, ImageSource img)
        {
            _previewImage.Source = img;
            _fallbackBadgeBox.Visibility = Visibility.Collapsed;
            _frame.Background = ThumbnailService.NeedsLightPaperBackdrop(entry.Extension)
                ? (Brush)ThemeResources.PaperLight
                : ThemeResources.CheckerboardBrush;
        }

        private void UpdateMetadataLine(FileEntry entry)
        {
            string dims = string.IsNullOrEmpty(entry.DimensionsText) ? string.Empty : " • " + entry.DimensionsText;
            string hist = string.IsNullOrEmpty(entry.HistoryAction) ? string.Empty : " • " + entry.HistoryAction;
            string line = string.Format("{0}{1} • {2}{3}",
                entry.FormattedSize,
                dims,
                entry.FormattedDate,
                hist);
            _metaLineText.Text = line;
            _metaLineText.ToolTip = line + "\n" + entry.FullPath;
        }

        private void SetButtonsEnabled(bool canImport, bool exists)
        {
            _btnImport.IsEnabled = canImport;
            _btnCenter.IsEnabled = canImport;
            _btnOpen.IsEnabled = exists;
            _btnReveal.IsEnabled = exists;
            _btnExpand.IsEnabled = exists && _currentEntry != null && !_currentEntry.IsDirectory;
        }

        private void CancelPending()
        {
            if (_loadCts != null)
            {
                _loadCts.Cancel();
                _loadCts.Dispose();
                _loadCts = null;
            }
        }
    }

    public sealed class QuickLookOverlay : Border
    {
        private readonly ThumbnailService _thumbnails;
        private readonly Border _canvas;
        private readonly Image _image;
        private readonly TextBlock _title;
        private readonly TextBlock _meta;
        private readonly Border _badgeBox;
        private readonly TextBlock _badgeText;
        private FileEntry _entry;
        private CancellationTokenSource _cts;

        public event Action CloseRequested;
        public event Action<int> StepRequested;
        public event Action<FileEntry> ImportRequested;
        public event Action<FileEntry> OpenRequested;

        public QuickLookOverlay(ThumbnailService thumbnails)
        {
            _thumbnails = thumbnails;
            Background = new SolidColorBrush(Color.FromArgb(228, 16, 16, 20));
            Visibility = Visibility.Collapsed;
            Padding = new Thickness(16);

            MouseDown += (s, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, this))
                {
                    Close();
                }
            };

            Border card = new Border
            {
                Background = ThemeResources.BgPanel,
                BorderBrush = ThemeResources.BorderStrong,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12)
            };

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleStack = new StackPanel();
            _title = new TextBlock
            {
                Foreground = ThemeResources.TextPrimary,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _meta = new TextBlock
            {
                Foreground = ThemeResources.TextSecondary,
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0)
            };
            titleStack.Children.Add(_title);
            titleStack.Children.Add(_meta);
            Grid.SetColumn(titleStack, 0);
            top.Children.Add(titleStack);

            Button closeBtn = new Button
            {
                Content = ThemeResources.CreateIcon(ThemeResources.IconClose, ThemeResources.TextSecondary, 14),
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                ToolTip = "Fechar (Esc)"
            };
            closeBtn.Click += (s, e) => Close();
            Grid.SetColumn(closeBtn, 1);
            top.Children.Add(closeBtn);
            Grid.SetRow(top, 0);
            layout.Children.Add(top);

            Grid stage = new Grid();
            _canvas = new Border
            {
                Background = ThemeResources.CheckerboardBrush,
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true
            };
            Grid imgHost = new Grid();
            _image = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(10) };
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);

            _badgeBox = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(18, 10, 18, 10),
                Visibility = Visibility.Collapsed
            };
            _badgeText = new TextBlock { Foreground = Brushes.White, FontSize = 20, FontWeight = FontWeights.Bold };
            _badgeBox.Child = _badgeText;

            imgHost.Children.Add(_image);
            imgHost.Children.Add(_badgeBox);
            _canvas.Child = imgHost;
            stage.Children.Add(_canvas);

            Button prevBtn = new Button
            {
                Content = ThemeResources.CreateIcon(ThemeResources.IconBack, ThemeResources.TextPrimary, 18),
                Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(6, 12, 6, 12),
                Opacity = 0.88,
                ToolTip = "Anterior"
            };
            prevBtn.Click += (s, e) =>
            {
                Action<int> h = StepRequested;
                if (h != null) h(-1);
            };

            Button nextBtn = new Button
            {
                Content = ThemeResources.CreateIcon(ThemeResources.IconForward, ThemeResources.TextPrimary, 18),
                Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(6, 12, 6, 12),
                Opacity = 0.88,
                ToolTip = "Próximo"
            };
            nextBtn.Click += (s, e) =>
            {
                Action<int> h = StepRequested;
                if (h != null) h(1);
            };

            stage.Children.Add(prevBtn);
            stage.Children.Add(nextBtn);
            Grid.SetRow(stage, 1);
            layout.Children.Add(stage);

            WrapPanel bottom = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };

            Button btnOpen = new Button
            {
                Content = "Abrir",
                Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"],
                Margin = new Thickness(0, 0, 8, 0)
            };
            btnOpen.Click += (s, e) =>
            {
                if (_entry != null)
                {
                    Action<FileEntry> h = OpenRequested;
                    if (h != null) h(_entry);
                    Close();
                }
            };

            Button btnImport = new Button
            {
                Content = "Importar no CorelDRAW",
                Style = (Style)ThemeResources.DarkResources["AccentButtonStyle"],
                Margin = new Thickness(0, 0, 8, 0)
            };
            btnImport.Click += (s, e) =>
            {
                if (_entry != null)
                {
                    Action<FileEntry> h = ImportRequested;
                    if (h != null) h(_entry);
                    Close();
                }
            };

            Button btnCloseText = new Button
            {
                Content = "Fechar (Esc)",
                Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"]
            };
            btnCloseText.Click += (s, e) => Close();

            bottom.Children.Add(btnOpen);
            bottom.Children.Add(btnImport);
            bottom.Children.Add(btnCloseText);
            Grid.SetRow(bottom, 2);
            layout.Children.Add(bottom);

            card.Child = layout;
            Child = card;
        }

        public void Show(FileEntry entry)
        {
            if (entry == null) return;
            _entry = entry;
            Visibility = Visibility.Visible;
            _title.Text = entry.Name;
            _meta.Text = string.Format("{0} • {1} • {2}", entry.BadgeText, entry.FormattedSize, entry.FormattedDate);

            if (entry.Thumbnail != null)
            {
                _image.Source = entry.Thumbnail;
                _badgeBox.Visibility = Visibility.Collapsed;
                _canvas.Background = ThumbnailService.NeedsLightPaperBackdrop(entry.Extension)
                    ? (Brush)ThemeResources.PaperLight
                    : ThemeResources.CheckerboardBrush;
            }
            else
            {
                _image.Source = null;
                _canvas.Background = ThemeResources.BgHeader;
                _badgeBox.Background = ThemeResources.BrushFromHex(entry.BadgeColorHex);
                _badgeText.Text = entry.BadgeText;
                _badgeBox.Visibility = Visibility.Visible;
            }

            if (_cts != null)
            {
                _cts.Cancel();
                _cts.Dispose();
            }
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;

            _thumbnails.RequestHighResPreviewAsync(entry.FullPath, 760, ct).ContinueWith(t =>
            {
                if (ct.IsCancellationRequested) return;
                PreviewPayload payload = t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? t.Result : null;
                if (payload == null || payload.Image == null) return;

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ct.IsCancellationRequested || _entry == null ||
                        !string.Equals(_entry.FullPath, entry.FullPath, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                    _image.Source = payload.Image;
                    _badgeBox.Visibility = Visibility.Collapsed;
                    _canvas.Background = ThumbnailService.NeedsLightPaperBackdrop(entry.Extension)
                        ? (Brush)ThemeResources.PaperLight
                        : ThemeResources.CheckerboardBrush;
                    if (!string.IsNullOrEmpty(payload.DimensionsText))
                    {
                        _meta.Text = string.Format("{0} • {1} • {2} • {3}",
                            entry.BadgeText, entry.FormattedSize, payload.DimensionsText, entry.FormattedDate);
                    }
                }));
            });
        }

        public void Close()
        {
            if (_cts != null)
            {
                _cts.Cancel();
                _cts.Dispose();
                _cts = null;
            }
            Visibility = Visibility.Collapsed;
            Action h = CloseRequested;
            if (h != null) h();
        }
    }
}
