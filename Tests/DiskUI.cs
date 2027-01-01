using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal partial class MainWindow
    {
        public void VerifyDisk(SpaceIndex result)
        {
            Navigate(6);
            Picture("disks");
            space = result;
            currentFolder = result.Root;
            entries = SpaceRow.Query(currentFolder, 0, null, CancellationToken.None);
            Render(true);
            Picture("space-small", 940, 630);
            var file = entries.First(row => row.Label == "kapak.png");
            Explore(file);
            Picture("file");
            if (selectedFile != file.Node) throw new Exception("select file");
            selectedFile = null;
            spaceMode = 2;
            entries = SpaceRow.Query(currentFolder, 2, null, CancellationToken.None);
            Render(true);
            Picture("file-types");
            spaceMode = 0;

            // This preview uses a synthetic archive, with no user paths.
            DateTime stamp = DateTime.UtcNow;
            currentFolder = new SpaceNode(null, @"D:\Örnek arşiv", true, 0, stamp);
            string[] names = { "Oyunlar", "Video projeleri", "Yedekler", "Fotoğraflar", "Tasarım", "İndirilenler", "Müzik", "Belgeler", "Diğer çalışmalar" };
            int[] sizes = { 88, 53, 29, 21, 18, 15, 11, 8, 7 };
            for (int i = 0; i < sizes.Length; i++)
            {
                var node = new SpaceNode(currentFolder, names[i], true, (long)sizes[i] << 30, stamp);
                node.FileCount = sizes[i] * 29;
                currentFolder.FileCount += node.FileCount;
                currentFolder.Bytes += node.Bytes;
            }
            space = new SpaceIndex { Root = currentFolder };
            entries = SpaceRow.Query(currentFolder, 0, null, CancellationToken.None);
            Render(true);
            Picture("space");
            Navigate(0);
        }
    }
}
