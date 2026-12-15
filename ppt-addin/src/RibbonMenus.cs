using System.Xml.Linq;

namespace IconShapes
{
    internal static class RibbonMenus
    {
        public static readonly XNamespace Namespace = "http://schemas.microsoft.com/office/2009/07/customui";

        // PowerPoint's Office Fluent IDs distinguish mixed selections, shapes,
        // bitmaps and Office graphics such as SVG icons.
        private static readonly string[] ObjectMenus =
        {
            "Shape", "ObjectsGroup", "Picture", "Graphic", "ShapeConnector", "ShapeFreeform"
        };

        public static XElement Create()
        {
            var result = new XElement(Namespace + "contextMenus");
            foreach (var name in ObjectMenus)
            {
                result.Add(new XElement(Namespace + "contextMenu", new XAttribute("idMso", "ContextMenu" + name),
                    new XElement(Namespace + "menu", new XAttribute("id", "Collect" + name),
                        new XAttribute("label", "收藏所选"), new XAttribute("insertAfterMso", "PasteGalleryMini"),
                        new XAttribute("getImage", "GetRibbonImage"),
                        Button(name, "Group", "存为组图", "OnCaptureGroup"),
                        Button(name, "Shape", "存为形状", "OnCaptureShape", true),
                        Button(name, "Icon", "存为图标", "OnCaptureIcon", true),
                        new XElement(Namespace + "menuSeparator", new XAttribute("id", "CollectSeparator" + name)),
                        Button(name, "Template", "加入已有模板", "OnAddToTemplate"))));
            }
            return result;
        }

        private static XElement Button(string menu, string suffix, string label, string action, bool single = false)
        {
            var button = new XElement(Namespace + "button",
                new XAttribute("id", "Collect" + menu + suffix),
                new XAttribute("label", label), new XAttribute("onAction", action));
            if (single) button.SetAttributeValue("getEnabled", "CanCaptureSingle");
            return button;
        }
    }
}
