using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Corel.Interop.VGCore;

namespace CorelExplorer.Services
{
    public sealed class ActionOutcome
    {
        public bool Success { get; set; }
        public string ActionLabel { get; set; }
        public string Message { get; set; }
    }

    public sealed class CorelBridge : IDisposable
    {
        private readonly Application _app;
        private bool _eventsHooked;

        public bool IsConnected
        {
            get { return _app != null; }
        }

        public event Action<string, string> FileActivityObserved;

        public CorelBridge(Application app)
        {
            _app = app;
            HookEvents();
        }

        private void HookEvents()
        {
            if (_app == null || _eventsHooked)
            {
                return;
            }

            try
            {
                _app.DocumentOpen += OnDocumentOpen;
                _app.DocumentAfterSave += OnDocumentAfterSave;
                _app.DocumentAfterExport += OnDocumentAfterExport;
                ((DIVGApplicationEvents_Event)_app).Quit += OnAppQuit;
                _eventsHooked = true;
            }
            catch
            {
                _eventsHooked = false;
            }
        }

        private void UnhookEvents()
        {
            if (_app == null || !_eventsHooked)
            {
                return;
            }

            try
            {
                _app.DocumentOpen -= OnDocumentOpen;
                _app.DocumentAfterSave -= OnDocumentAfterSave;
                _app.DocumentAfterExport -= OnDocumentAfterExport;
                ((DIVGApplicationEvents_Event)_app).Quit -= OnAppQuit;
            }
            catch
            {
                // Ignore COM teardown errors
            }
            finally
            {
                _eventsHooked = false;
            }
        }

        private void OnDocumentOpen(Document doc, string fileName)
        {
            string path = !string.IsNullOrEmpty(fileName) ? fileName : (doc != null ? SafeGetFullFileName(doc) : string.Empty);
            RaiseActivity(path, "Aberto");
        }

        private void OnDocumentAfterSave(Document doc, bool saveAs, string fileName)
        {
            string path = !string.IsNullOrEmpty(fileName) ? fileName : (doc != null ? SafeGetFullFileName(doc) : string.Empty);
            RaiseActivity(path, "Salvo");
        }

        private void OnDocumentAfterExport(Document doc, string fileName, cdrFilter filter, bool saveBitmap)
        {
            RaiseActivity(fileName, "Exportado");
        }

        private void OnAppQuit()
        {
            UnhookEvents();
        }

        private static string SafeGetFullFileName(Document doc)
        {
            try
            {
                return !string.IsNullOrEmpty(doc.FullFileName) ? doc.FullFileName : doc.FileName;
            }
            catch
            {
                return string.Empty;
            }
        }

        private void RaiseActivity(string filePath, string actionLabel)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return;
            }

            Action<string, string> handler = FileActivityObserved;
            if (handler != null)
            {
                handler(filePath, actionLabel);
            }
        }

        public List<string> GetCorelRecentFiles()
        {
            List<string> results = new List<string>();
            if (_app == null)
            {
                return results;
            }

            try
            {
                RecentFiles recents = _app.RecentFiles;
                if (recents == null)
                {
                    return results;
                }

                int count = recents.Count;
                for (int i = 1; i <= count; i++)
                {
                    try
                    {
                        RecentFile rf = recents[i];
                        if (rf != null && !string.IsNullOrWhiteSpace(rf.FullName))
                        {
                            results.Add(rf.FullName);
                        }
                    }
                    catch
                    {
                        // Skip individual recent file entry failures
                    }
                }
            }
            catch
            {
                // Ignore COM errors reading recent files
            }

            return results;
        }

        public ActionOutcome SmartActivateFile(string fullPath)
        {
            if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
            {
                return new ActionOutcome
                {
                    Success = false,
                    Message = "Arquivo não encontrado."
                };
            }

            string ext = (Path.GetExtension(fullPath) ?? string.Empty).ToLowerInvariant();
            if (ext == ".cdr" || ext == ".cdt")
            {
                return OpenDocument(fullPath);
            }

            if (FileSystemService.IsImportableGraphic(ext))
            {
                return ImportFile(fullPath, false);
            }

            return OpenWithSystemDefault(fullPath);
        }

        public ActionOutcome OpenDocument(string fullPath)
        {
            if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
            {
                return new ActionOutcome { Success = false, Message = "Arquivo não encontrado." };
            }

            if (_app == null)
            {
                return new ActionOutcome
                {
                    Success = false,
                    ActionLabel = "Aberto",
                    Message = "Modo Preview (CorelDRAW não conectado): " + Path.GetFileName(fullPath)
                };
            }

            try
            {
                string ext = (Path.GetExtension(fullPath) ?? string.Empty).ToLowerInvariant();
                Document doc;
                if (ext == ".cdt")
                {
                    doc = _app.CreateDocumentFromTemplate(fullPath, true);
                }
                else
                {
                    doc = _app.OpenDocument(fullPath, 0);
                }

                if (doc != null)
                {
                    doc.Activate();
                }

                return new ActionOutcome
                {
                    Success = true,
                    ActionLabel = "Aberto",
                    Message = "Aberto: " + Path.GetFileName(fullPath)
                };
            }
            catch (Exception ex)
            {
                return new ActionOutcome
                {
                    Success = false,
                    Message = "Erro ao abrir: " + ex.Message
                };
            }
        }

        public ActionOutcome ImportFile(string fullPath, bool centerOnPage)
        {
            if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
            {
                return new ActionOutcome { Success = false, Message = "Arquivo não encontrado." };
            }

            if (_app == null)
            {
                return new ActionOutcome
                {
                    Success = false,
                    ActionLabel = "Importado",
                    Message = "Modo Preview (CorelDRAW não conectado): " + Path.GetFileName(fullPath)
                };
            }

            Document doc = null;
            bool startedCommandGroup = false;
            try
            {
                doc = _app.ActiveDocument;
                if (doc == null)
                {
                    doc = _app.CreateDocument();
                }

                if (doc == null || doc.ActiveLayer == null)
                {
                    return new ActionOutcome { Success = false, Message = "Nenhum documento/camada ativa no CorelDRAW." };
                }

                doc.BeginCommandGroup("Importar via Explorador");
                startedCommandGroup = true;

                StructImportOptions opt = _app.CreateStructImportOptions();
                opt.MaintainLayers = true;

                ImportFilter filter = doc.ActiveLayer.ImportEx(fullPath, cdrFilter.cdrAutoSense, opt);
                if (filter != null)
                {
                    filter.Finish();
                }

                if (centerOnPage && doc.ActivePage != null && doc.SelectionRange != null && doc.SelectionRange.Count > 0)
                {
                    doc.SelectionRange.CenterX = doc.ActivePage.CenterX;
                    doc.SelectionRange.CenterY = doc.ActivePage.CenterY;
                }

                doc.EndCommandGroup();
                startedCommandGroup = false;

                return new ActionOutcome
                {
                    Success = true,
                    ActionLabel = "Importado",
                    Message = (centerOnPage ? "Importado no centro: " : "Importado: ") + Path.GetFileName(fullPath)
                };
            }
            catch (Exception ex)
            {
                if (startedCommandGroup && doc != null)
                {
                    try { doc.EndCommandGroup(); } catch { }
                }

                return new ActionOutcome
                {
                    Success = false,
                    Message = "Erro ao importar: " + ex.Message
                };
            }
        }

        public ActionOutcome ImportFiles(IEnumerable<string> paths, bool centerOnPage)
        {
            int ok = 0;
            int fail = 0;
            string lastErr = string.Empty;

            foreach (string path in paths)
            {
                if (File.Exists(path))
                {
                    ActionOutcome res = ImportFile(path, centerOnPage);
                    if (res.Success) ok++;
                    else
                    {
                        fail++;
                        lastErr = res.Message;
                    }
                }
            }

            if (ok > 0 && fail == 0)
            {
                return new ActionOutcome
                {
                    Success = true,
                    ActionLabel = "Importado",
                    Message = string.Format("{0} arquivo(s) importado(s) com sucesso.", ok)
                };
            }

            if (ok > 0)
            {
                return new ActionOutcome
                {
                    Success = true,
                    ActionLabel = "Importado",
                    Message = string.Format("{0} importado(s), {1} falha(s).", ok, fail)
                };
            }

            return new ActionOutcome
            {
                Success = false,
                Message = string.IsNullOrEmpty(lastErr) ? "Nenhum arquivo importado." : lastErr
            };
        }

        public static ActionOutcome OpenWithSystemDefault(string fullPath)
        {
            try
            {
                Process.Start(new ProcessStartInfo(fullPath) { UseShellExecute = true });
                return new ActionOutcome
                {
                    Success = true,
                    ActionLabel = "Aberto",
                    Message = "Aberto no aplicativo padrão: " + Path.GetFileName(fullPath)
                };
            }
            catch (Exception ex)
            {
                return new ActionOutcome
                {
                    Success = false,
                    Message = "Erro ao abrir externamente: " + ex.Message
                };
            }
        }

        public static void RevealInWindowsExplorer(string fullPath)
        {
            try
            {
                if (File.Exists(fullPath) || Directory.Exists(fullPath))
                {
                    Process.Start("explorer.exe", "/select,\"" + fullPath + "\"");
                }
                else
                {
                    string dir = Path.GetDirectoryName(fullPath);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        Process.Start("explorer.exe", "\"" + dir + "\"");
                    }
                }
            }
            catch
            {
                // Ignore explorer launch failures
            }
        }

        public void Dispose()
        {
            UnhookEvents();
        }
    }
}
