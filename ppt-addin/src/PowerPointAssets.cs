using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Office = Microsoft.Office.Core;
using Ppt = Microsoft.Office.Interop.PowerPoint;

namespace IconShapes
{
    internal sealed class PowerPointAssets
    {
        private readonly Ppt.Application app;
        private readonly LibraryStore store;
        private const Office.MsoTriState Yes = Office.MsoTriState.msoTrue;
        private const Office.MsoTriState No = Office.MsoTriState.msoFalse;
        private const Ppt.PpSaveAsFileType Pptx = Ppt.PpSaveAsFileType.ppSaveAsOpenXMLPresentation;

        public PowerPointAssets(Ppt.Application app, LibraryStore store)
        {
            this.app = app;
            this.store = store;
        }

        public Ppt.Slide CurrentSlide()
        {
            if (app.Windows.Count == 0)
                throw new InvalidOperationException("请先打开演示文稿。");
            var window = app.ActiveWindow;
            if (window.ViewType != Ppt.PpViewType.ppViewNormal &&
                window.ViewType != Ppt.PpViewType.ppViewSlide)
                throw new InvalidOperationException("请切换到普通视图并选择一张幻灯片。");
            if (window.View.Slide is Ppt.Slide slide) return slide;
            throw new InvalidOperationException("请先选择一张幻灯片。");
        }

        public Ppt.ShapeRange SelectedShapes()
        {
            if (app.Windows.Count != 0)
            {
                var selection = app.ActiveWindow.Selection;
                if (selection.Type == Ppt.PpSelectionType.ppSelectionShapes)
                    return selection.HasChildShapeRange ? selection.ChildShapeRange : selection.ShapeRange;
            }
            throw new InvalidOperationException("请先框选或选中要收藏的对象。");
        }

        public void CaptureShapes(Asset asset, Ppt.ShapeRange shapes)
        {
            var source = app.ActivePresentation;
            store.Add(asset, (file, preview) =>
            {
                WithPresentation(app.Presentations.Add(No), deck =>
                {
                    SetSize(deck, source);
                    var slide = deck.Slides.Add(1, Ppt.PpSlideLayout.ppLayoutBlank);
                    var pasted = CopyShapes(shapes, slide);
                    ExportShapes(pasted, slide, preview);
                    deck.SaveAs(file, Pptx, No);
                });
            });
        }

        public IReadOnlyList<string> TemplateSlides(Asset asset)
        {
            using (var temporary = new TemporaryFolder())
            {
                var source = store.CopyPayload(asset, temporary.Path);
                var titles = new List<string>();
                WithPresentation(OpenHidden(source), deck =>
                {
                    for (var number = 1; number <= deck.Slides.Count; number++)
                    {
                        var shapes = deck.Slides[number].Shapes;
                        var title = shapes.HasTitle == Yes ? shapes.Title.TextFrame.TextRange.Text : "";
                        titles.Add(number + "  " + (string.IsNullOrWhiteSpace(title)
                            ? "幻灯片 " + number : title.Replace('\r', ' ').Replace('\n', ' ')));
                    }
                });
                return titles;
            }
        }

        public void AddToTemplate(Asset template, int index, Ppt.ShapeRange shapes)
        {
            var version = new Asset
            {
                Name = template.Name, CategoryId = template.CategoryId, Tags = template.Tags,
                Kind = AssetKind.Template, Previous = template.Id
            };
            store.Add(version, (file, preview) =>
            {
                using (var temporary = new TemporaryFolder())
                {
                    var source = store.CopyPayload(template, temporary.Path);
                    WithPresentation(OpenHidden(source), deck =>
                    {
                        var slide = deck.Slides[index];
                        CopyShapes(shapes, slide);
                        ExportSlide(slide, deck, preview);
                        deck.SaveAs(file, Pptx, No);
                    });
                }
            });
        }

        public void CaptureSlide(Asset asset, Ppt.Slide source)
        {
            var original = app.ActivePresentation;
            var index = source.SlideIndex;
            if (asset.Kind == AssetKind.Layout || asset.Kind == AssetKind.Master)
            {
                CaptureDesign(asset, source, original);
                return;
            }

            store.Add(asset, (file, preview) =>
            {
                using (var temporary = new TemporaryFolder())
                {
                    var path = Path.Combine(temporary.Path, "source.pptx");
                    original.SaveCopyAs(path, Pptx, Office.MsoTriState.msoTriStateMixed);
                    WithPresentation(OpenHidden(path), deck =>
                    {
                        var slide = deck.Slides[index];
                        if (asset.Kind == AssetKind.Background)
                        {
                            slide.DisplayMasterShapes = No;
                            for (var number = slide.Shapes.Count; number >= 1; number--)
                                slide.Shapes[number].Delete();
                            ExportSlide(slide, deck, file, 2560);
                            ExportSlide(slide, deck, preview);
                            return;
                        }

                        for (var number = deck.Slides.Count; number >= 1; number--)
                            if (number != index) deck.Slides[number].Delete();
                        // Keep the slide's own design and layout. Remove unrelated designs.
                        var designIndex = slide.Design.Index;
                        for (var number = deck.Designs.Count; number >= 1; number--)
                            if (number != designIndex) deck.Designs[number].Delete();

                        ExportSlide(slide, deck, preview);
                        deck.SaveAs(file, Pptx, Office.MsoTriState.msoTriStateMixed);
                    });
                }
            });
        }

        private void CaptureDesign(Asset asset, Ppt.Slide source, Ppt.Presentation original)
        {
            asset.LayoutIndex = source.CustomLayout.Index;
            var design = source.Design;
            store.Add(asset, (file, preview) =>
            {
                WithPresentation(app.Presentations.Add(No), deck =>
                {
                    SetSize(deck, original);
                    var copy = deck.Designs.Clone(design, 1);
                    copy.Preserved = Yes;
                    var slide = deck.Slides.AddSlide(1, copy.SlideMaster.CustomLayouts[asset.LayoutIndex]);
                    for (var index = deck.Designs.Count; index > 1; index--) deck.Designs[index].Delete();
                    ExportSlide(slide, deck, preview);
                    deck.SaveAs(file, Pptx, Office.MsoTriState.msoTriStateMixed);
                });
            });
        }

        public void Import(Asset asset, string path)
        {
            store.Add(asset, (file, preview) =>
            {
                if (asset.Kind == AssetKind.Template)
                {
                    WithPresentation(OpenHidden(path), deck =>
                    {
                        if (deck.Slides.Count == 0)
                            deck.Slides.AddSlide(1, deck.SlideMaster.CustomLayouts[1]);
                        ExportSlide(deck.Slides[1], deck, preview);
                        deck.SaveAs(file, Pptx, Office.MsoTriState.msoTriStateMixed);
                    });
                    return;
                }

                File.Copy(path, file);
                WithPresentation(app.Presentations.Add(No), deck =>
                {
                    var slide = deck.Slides.Add(1, Ppt.PpSlideLayout.ppLayoutBlank);
                    var picture = AddPicture(slide, deck, file);
                    ExportShapes(picture, slide, preview);
                });
            });
        }

        public void Use(Asset asset, bool importMaster = false)
        {
            using (var temporary = new TemporaryFolder())
            {
                var path = store.CopyPayload(asset, temporary.Path);
                if (asset.Kind == AssetKind.Template || (asset.Kind == AssetKind.Master && !importMaster))
                {
                    // Untitled instantiates an independent, unsaved presentation.
                    OpenUntitled(path, Yes);
                    return;
                }
                if (asset.Kind == AssetKind.Master)
                {
                    if (app.Windows.Count == 0) throw new InvalidOperationException("请先打开目标演示文稿。");
                    var target = app.ActivePresentation;
                    WithPresentation(OpenHidden(path), source =>
                    {
                        var design = target.Designs.Clone(source.Slides[1].Design);
                        design.Preserved = Yes;
                    });
                    return;
                }

                var slide = CurrentSlide();
                var deck = app.ActivePresentation;
                switch (asset.Kind)
                {
                    case AssetKind.Background:
                        slide.Background.Fill.UserPicture(path);
                        slide.FollowMasterBackground = No;
                        break;
                    case AssetKind.Slide:
                        InsertSlide(path, slide.SlideIndex, deck);
                        break;
                    case AssetKind.Layout:
                        WithPresentation(OpenHidden(path), source =>
                        {
                            var design = deck.Designs.Clone(source.Slides[1].Design);
                            var inserted = deck.Slides.AddSlide(slide.SlideIndex + 1,
                                design.SlideMaster.CustomLayouts[asset.LayoutIndex]);
                            app.ActiveWindow.View.GotoSlide(inserted.SlideIndex);
                        });
                        break;
                    case AssetKind.Icon when asset.Extension != ".pptx":
                        AddPicture(slide, deck, path).Select();
                        break;
                    default:
                        WithPresentation(OpenHidden(path), source =>
                        {
                            var shapes = source.Slides[1].Shapes.Range();
                            var pasted = CopyShapes(shapes, slide);
                            pasted.Select();
                        });
                        break;
                }
            }
        }

        private void InsertSlide(string path, int afterIndex, Ppt.Presentation target)
        {
            WithPresentation(OpenHidden(path), source =>
            {
                var from = source.Slides[1];
                var layoutIndex = from.CustomLayout.Index;
                var follow = from.FollowMasterBackground;
                var showMaster = from.DisplayMasterShapes;
                var design = target.Designs.Clone(from.Design);
                Ppt.Slide inserted = null;
                try
                {
                    if (target.Slides.InsertFromFile(path, afterIndex, 1, 1) != 1)
                        throw new InvalidOperationException("PowerPoint 未能插入收藏的幻灯片。");
                    inserted = target.Slides[afterIndex + 1];
                    inserted.Design = design;
                    inserted.CustomLayout = design.SlideMaster.CustomLayouts[layoutIndex];
                    inserted.FollowMasterBackground = follow;
                    inserted.DisplayMasterShapes = showMaster;
                }
                catch
                {
                    inserted?.Delete();
                    design.Delete();
                    throw;
                }
                app.ActiveWindow.View.GotoSlide(inserted.SlideIndex);
            });
        }

        private static Ppt.Shape AddPicture(Ppt.Slide slide, Ppt.Presentation deck, string path)
        {
            var picture = slide.Shapes.AddPicture(path, No, Yes, 0, 0, -1, -1);
            picture.LockAspectRatio = Yes;
            var scale = Math.Min(1f, Math.Min(deck.PageSetup.SlideWidth * 0.8f / picture.Width,
                deck.PageSetup.SlideHeight * 0.8f / picture.Height));
            picture.Width *= scale;
            picture.Left = (deck.PageSetup.SlideWidth - picture.Width) / 2;
            picture.Top = (deck.PageSetup.SlideHeight - picture.Height) / 2;
            return picture;
        }

        private static Ppt.ShapeRange CopyShapes(Ppt.ShapeRange source, Ppt.Slide destination)
        {
            var left = source.Left;
            var top = source.Top;
            var count = source.Count;
            Ppt.ShapeRange pasted = null;
            // Clipboard data is rendered by PowerPoint. A short retry covers
            // transient clipboard contention without switching to a picture format.
            for (var attempt = 0; ; attempt++)
            {
                source.Copy();
                try { pasted = destination.Shapes.Paste(); break; }
                catch (COMException) when (attempt < 2) { Thread.Sleep(100); }
            }
            try
            {
                if (pasted.Count != count)
                    throw new InvalidOperationException("PowerPoint 粘贴后的对象数量与选区不一致。");
                var dx = left - pasted.Left;
                var dy = top - pasted.Top;
                for (var number = 1; number <= pasted.Count; number++)
                {
                    var shape = pasted[number];
                    shape.IncrementLeft(dx);
                    shape.IncrementTop(dy);
                }
                return pasted;
            }
            catch
            {
                pasted.Delete();
                throw;
            }
        }

        private static void SetSize(Ppt.Presentation target, Ppt.Presentation source)
        {
            target.PageSetup.SlideWidth = source.PageSetup.SlideWidth;
            target.PageSetup.SlideHeight = source.PageSetup.SlideHeight;
        }

        private static void ExportSlide(Ppt.Slide slide, Ppt.Presentation deck, string path, int width = 512)
        {
            var height = Math.Max(1, (int)Math.Round(width * (double)deck.PageSetup.SlideHeight / deck.PageSetup.SlideWidth));
            slide.Export(path, "PNG", width, height);
        }

        private static void ExportShapes(Ppt.ShapeRange range, Ppt.Slide slide, string path)
        {
            try
            {
                range.Export(path, Ppt.PpShapeFormat.ppShapeFormatPNG);
            }
            catch (COMException)
            {
                var presentation = (Ppt.Presentation)slide.Parent;
                ExportSlide(slide, presentation, path);
            }
        }

        private static void ExportShapes(Ppt.Shape shape, Ppt.Slide slide, string path)
        {
            try
            {
                shape.Export(path, Ppt.PpShapeFormat.ppShapeFormatPNG);
            }
            catch (COMException)
            {
                var presentation = (Ppt.Presentation)slide.Parent;
                ExportSlide(slide, presentation, path);
            }
        }

        private Ppt.Presentation OpenHidden(string path) => OpenUntitled(path, No);

        private Ppt.Presentation OpenUntitled(string path, Office.MsoTriState withWindow)
        {
            var security = app.AutomationSecurity;
            try
            {
                app.AutomationSecurity = Office.MsoAutomationSecurity.msoAutomationSecurityForceDisable;
                return app.Presentations.Open(path, No, Yes, withWindow);
            }
            finally { app.AutomationSecurity = security; }
        }

        private static void WithPresentation(Ppt.Presentation deck, Action<Ppt.Presentation> action)
        {
            try { action(deck); }
            finally
            {
                deck.Saved = Yes;
                deck.Close();
            }
        }
    }
}
