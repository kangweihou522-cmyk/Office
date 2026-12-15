using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Linq;
using Office = Microsoft.Office.Core;
using Ppt = Microsoft.Office.Interop.PowerPoint;

namespace IconShapes
{
    // Office's native IDTExtensibility2 dispatch contract.
    [ComImport, Guid("B65AD801-ABAF-11D0-BB8B-00A0C90F2744")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    public interface IDTExtensibility2
    {
        [DispId(1)] void OnConnection([In, MarshalAs(UnmanagedType.IDispatch)] object application,
            int connectMode, [In, MarshalAs(UnmanagedType.IDispatch)] object addIn, [In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(2)] void OnDisconnection(int removeMode, [In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(3)] void OnAddInsUpdate([In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(4)] void OnStartupComplete([In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(5)] void OnBeginShutdown([In, MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
    }

    [ComVisible(true)]
    [Guid(RegistrationIds.AddInGuid)]
    [ProgId(RegistrationIds.AddInProgId)]
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed class AddIn : IDTExtensibility2, Office.IRibbonExtensibility, Office.ICustomTaskPaneConsumer
    {
        private const string Caption = "图标形状系列";
        private static readonly XNamespace RibbonNamespace = RibbonMenus.Namespace;
        private Ppt.Application app;
        private Office.ICTPFactory factory;
        private Office.IRibbonUI ribbon;
        private LibraryStore store;
        private PowerPointAssets powerPoint;
        private readonly Dictionary<string, object> ribbonImages = new Dictionary<string, object>();
        private readonly Dictionary<int, Office.CustomTaskPane> panes = new Dictionary<int, Office.CustomTaskPane>();

        public void OnConnection(object application, int connectMode, object addIn, ref Array custom)
        {
            app = (Ppt.Application)application;
            app.WindowActivate += OnWindowActivate;
        }

        public void OnDisconnection(int removeMode, ref Array custom)
        {
            if (app != null) app.WindowActivate -= OnWindowActivate;
            foreach (var pane in panes.Values) DeletePane(pane);
            panes.Clear();
            ribbonImages.Clear();
            ribbon = null;
            factory = null;
            app = null;
        }

        public void OnStartupComplete(ref Array custom) { }
        public void OnAddInsUpdate(ref Array custom) { }
        public void OnBeginShutdown(ref Array custom) { }

        public void CTPFactoryAvailable(Office.ICTPFactory ctpFactory) => factory = ctpFactory;

        public string GetCustomUI(string ribbonId)
        {
            using (var stream = typeof(AddIn).Assembly.GetManifestResourceStream("IconShapes.Ribbon.xml"))
            using (var reader = new StreamReader(stream))
            {
                var document = XElement.Parse(reader.ReadToEnd());
                document.Add(RibbonMenus.Create());
                return document.ToString(SaveOptions.DisableFormatting);
            }
        }

        public void OnRibbonLoad(Office.IRibbonUI ribbonUi) => ribbon = ribbonUi;

        public object GetRibbonImage(Office.IRibbonControl control)
        {
            var id = control.Id;
            if (ribbonImages.TryGetValue(id, out var picture)) return picture;
            var glyph = Glyph.Star;
            var size = 16;
            switch (id)
            {
                case "OpenLibrary": glyph = Glyph.Library; size = 32; break;
                case "QuickInsert": size = 32; break;
                case "ImportFile": glyph = Glyph.Import; break;
                case "SaveCurrent": glyph = Glyph.Slide; break;
            }
            var color = glyph == Glyph.Star ? Color.FromArgb(153, 87, 16) : Color.FromArgb(35, 88, 168);
            using (var bitmap = Glyphs.Create(glyph, color, size, true))
                picture = RibbonPicture.Convert(bitmap);
            ribbonImages.Add(id, picture);
            return picture;
        }

        public bool CanCaptureSingle(Office.IRibbonControl control)
        {
            try
            {
                EnsureInitialized();
                return powerPoint.SelectedShapes().Count == 1;
            }
            catch (InvalidOperationException) { return false; }
            catch (COMException) { return false; }
        }

        public void OnOpen(Office.IRibbonControl control) => Run(OpenPane);

        public void OnCaptureGroup(Office.IRibbonControl control) => Run(() => SaveShapes(AssetKind.Group));
        public void OnCaptureShape(Office.IRibbonControl control) => Run(() => SaveShapes(AssetKind.Shape));
        public void OnCaptureIcon(Office.IRibbonControl control) => Run(() => SaveShapes(AssetKind.Icon));

        public void OnCaptureSlide(Office.IRibbonControl control) => Run(() =>
        {
            var slide = powerPoint.CurrentSlide();
            var kind = AssetKind.Slide;
            switch (control.Id)
            {
                case "SaveLayout": kind = AssetKind.Layout; break;
                case "SaveMaster": kind = AssetKind.Master; break;
                case "SaveBackground": kind = AssetKind.Background; break;
            }
            var asset = Prompts.AssetDetails(store, kind, null, BrowsedCategory());
            if (asset == null) return;
            if (kind == AssetKind.Background) asset.Extension = ".png";
            powerPoint.CaptureSlide(asset, slide);
            RefreshPanes();
            Notify("已收藏「" + asset.Name + "」。");
        });

        public void OnAddToTemplate(Office.IRibbonControl control) => Run(() =>
        {
            var selected = powerPoint.SelectedShapes();
            var templates = store.Read().Assets.Where(asset => asset.Kind == AssetKind.Template)
                .OrderBy(asset => asset.Name).ThenByDescending(asset => asset.Version).ToArray();
            if (templates.Length == 0)
                throw new InvalidOperationException("请先通过「导入文件」将 PPTX 或 POTX 导入素材库。");
            var target = Prompts.Choose("选择模板版本", templates.Select(Prompts.DisplayName).ToArray());
            if (target < 0) return;
            var template = templates[target];
            var slide = Prompts.Choose("选择目标幻灯片", powerPoint.TemplateSlides(template));
            if (slide < 0) return;
            powerPoint.AddToTemplate(template, slide + 1, selected);
            RefreshPanes();
            Notify("已将对象保存到「" + template.Name + "」的新版本。");
        });

        public void OnImport(Office.IRibbonControl control) => Run(() => Import());

        public string GetQuickInsert(Office.IRibbonControl control)
        {
            var menu = new XElement(RibbonNamespace + "menu");
            try
            {
                EnsureInitialized();
                foreach (var asset in store.Read().Assets.Where(x => x.Kind == AssetKind.Group && x.Starred)
                    .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    menu.Add(new XElement(RibbonNamespace + "button",
                        new XAttribute("id", "Quick" + asset.Id.ToString("N")),
                        new XAttribute("tag", asset.Id.ToString("D")),
                        new XAttribute("label", asset.Name),
                        new XAttribute("onAction", nameof(OnQuickInsert))));
                }
            }
            catch (Exception ex)
            {
                Report(ex);
            }

            if (!menu.HasElements)
                menu.Add(new XElement(RibbonNamespace + "button", new XAttribute("id", "NoStarredGroups"),
                    new XAttribute("label", "在素材库为组图标星"), new XAttribute("onAction", nameof(OnOpen))));
            return menu.ToString(SaveOptions.DisableFormatting);
        }

        public void OnQuickInsert(Office.IRibbonControl control) => Run(() =>
        {
            var id = Guid.Parse(control.Tag);
            var asset = store.Read().Assets.FirstOrDefault(x => x.Id == id && x.Kind == AssetKind.Group && x.Starred);
            if (asset == null) throw new InvalidOperationException("此组图已移除或取消标星。");
            powerPoint.Use(asset);
        });

        private void SaveShapes(AssetKind kind)
        {
            var selection = powerPoint.SelectedShapes();
            if (kind != AssetKind.Group && selection.Count != 1)
                throw new InvalidOperationException("图标和形状一次收藏一个对象。多选时请选择「存为组图」。");
            var asset = Prompts.AssetDetails(store, kind, null, BrowsedCategory());
            if (asset == null) return;
            powerPoint.CaptureShapes(asset, selection);
            RefreshPanes();
            Notify("已收藏「" + asset.Name + "」。");
        }

        private Guid? BrowsedCategory()
        {
            if (app.Windows.Count == 0 || !panes.TryGetValue(app.ActiveWindow.HWND, out var pane) || !pane.Visible)
                return null;
            return ((LibraryPane)pane.ContentControl).ActiveCategory;
        }

        private void Import(Guid? initialCategory = null)
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "导入素材", Filter = "支持的素材|*.svg;*.png;*.pptx;*.potx",
                CheckFileExists = true, Multiselect = false
            })
            {
                if (dialog.ShowDialog(new Owner(app)) != DialogResult.OK) return;
                var extension = Path.GetExtension(dialog.FileName).ToLowerInvariant();
                if (!new[] { ".svg", ".png", ".pptx", ".potx" }.Contains(extension))
                    throw new InvalidOperationException("请选择 SVG、PNG、PPTX 或 POTX 文件。");
                var image = extension == ".svg" || extension == ".png";
                var asset = Prompts.AssetDetails(store, image ? AssetKind.Icon : AssetKind.Template,
                    Path.GetFileNameWithoutExtension(dialog.FileName), initialCategory);
                if (asset == null) return;
                if (image) asset.Extension = extension;
                powerPoint.Import(asset, dialog.FileName);
                RefreshPanes();
                Notify("已导入「" + asset.Name + "」。");
            }
        }

        private void OpenPane()
        {
            if (app.Windows.Count == 0) throw new InvalidOperationException("请先打开演示文稿。");
            if (factory == null) throw new InvalidOperationException("PowerPoint 的任务窗格服务未加载。");
            var window = app.ActiveWindow;
            if (!panes.TryGetValue(window.HWND, out var pane))
            {
                pane = factory.CreateCTP(RegistrationIds.PaneProgId, Caption, window);
                try
                {
                    pane.DockPosition = Office.MsoCTPDockPosition.msoCTPDockPositionRight;
                    pane.DockPositionRestrict = Office.MsoCTPDockPositionRestrict.msoCTPDockPositionRestrictNone;
                    pane.Width = 400;
                    pane.Visible = true;
                    ((LibraryPane)pane.ContentControl).Initialize(store, Run, powerPoint.Use, Import, RefreshPanes, width => ResizePane(pane, width));
                    panes.Add(window.HWND, pane);
                }
                catch
                {
                    DeletePane(pane);
                    throw;
                }
            }
            ((LibraryPane)pane.ContentControl).RefreshLibrary();
            pane.Visible = true;
        }

        private static void ResizePane(Office.CustomTaskPane pane, int width)
        {
            if (width == 0)
            {
                pane.DockPosition = Office.MsoCTPDockPosition.msoCTPDockPositionFloating;
                pane.Width = 520;
                pane.Height = 680;
            }
            else
            {
                pane.DockPosition = Office.MsoCTPDockPosition.msoCTPDockPositionRight;
                pane.Width = width;
            }
        }

        private void OnWindowActivate(Ppt.Presentation presentation, Ppt.DocumentWindow window)
        {
            try
            {
                var handles = new HashSet<int>();
                for (var index = 1; index <= app.Windows.Count; index++) handles.Add(app.Windows[index].HWND);
                foreach (var handle in panes.Keys.Where(handle => !handles.Contains(handle)).ToArray())
                {
                    DeletePane(panes[handle]);
                    panes.Remove(handle);
                }
                if (panes.TryGetValue(window.HWND, out var pane) && pane.Visible)
                    ((LibraryPane)pane.ContentControl).RefreshLibrary();
                ribbon?.InvalidateControl("QuickInsert");
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }

        private static void DeletePane(Office.CustomTaskPane pane)
        {
            try { pane.Delete(); }
            catch (COMException ex) { Debug.WriteLine(ex); }
        }

        private void RefreshPanes()
        {
            foreach (var pane in panes.Values)
            {
                try { if (pane.Visible) ((LibraryPane)pane.ContentControl).RefreshLibrary(); }
                catch (COMException ex) { Debug.WriteLine(ex); }
            }
            ribbon?.InvalidateControl("QuickInsert");
        }

        private void EnsureInitialized()
        {
            if (store != null) return;
            var library = LibraryStore.ForCurrentUser();
            var previousCursor = Cursor.Current;
            try
            {
                Cursor.Current = Cursors.WaitCursor;
                StarterContent.Install(library);
            }
            finally { Cursor.Current = previousCursor; }
            powerPoint = new PowerPointAssets(app, library);
            store = library;
        }

        private void Run(Action action)
        {
            try
            {
                EnsureInitialized();
                action();
            }
            catch (Exception ex) { Report(ex); }
        }

        private void Report(Exception exception)
        {
            Debug.WriteLine(exception);
            MessageBox.Show(new Owner(app), exception.Message, Caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void Notify(string text)
        {
            MessageBox.Show(new Owner(app), text, Caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private sealed class Owner : IWin32Window
        {
            public Owner(Ppt.Application app) { Handle = app == null ? IntPtr.Zero : new IntPtr(app.HWND); }
            public IntPtr Handle { get; }
        }
    }
}
