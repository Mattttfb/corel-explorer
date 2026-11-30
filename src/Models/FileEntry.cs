using System;
using System.ComponentModel;
using System.Windows.Media;
using CorelExplorer.Services;

namespace CorelExplorer.Models
{
    public enum FileCategory
    {
        Folder,
        Corel,
        Image,
        Vector,
        Document,
        Other
    }

    public sealed class FileEntry : INotifyPropertyChanged
    {
        private ImageSource _thumbnail;
        private string _dimensionsText;
        private bool _isSelected;
        private string _historyAction;
        private DateTime? _historyTimestamp;
        private bool _isHistoryPinned;
        private string _formattedSize;
        private string _formattedDate;

        public string Name { get; set; }
        public string FullPath { get; set; }
        public string DirectoryPath { get; set; }
        public string Extension { get; set; }
        public bool IsDirectory { get; set; }
        public long FileSizeBytes { get; set; }
        public DateTime LastWriteTime { get; set; }
        public long LastWriteTimeUtcTicks { get; set; }
        public FileCategory Category { get; set; }
        public string BadgeText { get; set; }
        public string BadgeColorHex { get; set; }
        public bool ExistsOnDisk { get; set; }

        public string FormattedSize
        {
            get
            {
                if (_formattedSize == null)
                {
                    if (!ExistsOnDisk) _formattedSize = "Ausente";
                    else if (IsDirectory) _formattedSize = "Pasta";
                    else _formattedSize = FileSystemService.FormatFileSize(FileSizeBytes);
                }
                return _formattedSize;
            }
            set { _formattedSize = value; }
        }

        public string FormattedDate
        {
            get
            {
                if (_formattedDate == null)
                {
                    _formattedDate = (!ExistsOnDisk || LastWriteTime == DateTime.MinValue)
                        ? "--"
                        : LastWriteTime.ToString("dd/MM/yyyy HH:mm");
                }
                return _formattedDate;
            }
            set { _formattedDate = value; }
        }

        public string DimensionsText
        {
            get { return _dimensionsText; }
            set
            {
                if (_dimensionsText != value)
                {
                    _dimensionsText = value;
                    OnPropertyChanged("DimensionsText");
                }
            }
        }

        public ImageSource Thumbnail
        {
            get { return _thumbnail; }
            set
            {
                if (!ReferenceEquals(_thumbnail, value))
                {
                    _thumbnail = value;
                    OnPropertyChanged("Thumbnail");
                }
            }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged("IsSelected");
                }
            }
        }

        public string HistoryAction
        {
            get { return _historyAction; }
            set
            {
                if (_historyAction != value)
                {
                    _historyAction = value;
                    OnPropertyChanged("HistoryAction");
                }
            }
        }

        public DateTime? HistoryTimestamp
        {
            get { return _historyTimestamp; }
            set
            {
                if (_historyTimestamp != value)
                {
                    _historyTimestamp = value;
                    OnPropertyChanged("HistoryTimestamp");
                }
            }
        }

        public bool IsHistoryPinned
        {
            get { return _isHistoryPinned; }
            set
            {
                if (_isHistoryPinned != value)
                {
                    _isHistoryPinned = value;
                    OnPropertyChanged("IsHistoryPinned");
                }
            }
        }

        public FileEntry()
        {
            ExistsOnDisk = true;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }
}
