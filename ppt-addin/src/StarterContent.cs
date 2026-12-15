using System;
using System.IO;

namespace IconShapes
{
    internal static class StarterContent
    {
        public static int Install(LibraryStore library)
        {
            return library.InstallStarter(1, () =>
                typeof(StarterContent).Assembly.GetManifestResourceStream("IconShapes.StarterLibrary.zip")
                ?? throw new IOException("安装包中缺少内置素材库。"));
        }
    }
}
