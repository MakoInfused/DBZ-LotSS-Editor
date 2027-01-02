using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandledException;
            HexTools.Wpf.DropDownSearch.IsSearchableByDefault = true;
            HexTools.Core.TileCompressions.Register("LZ77 + RLE", Lz77Rle.Format);
            HexTools.Core.TileCompressions.Register("LZ77 + RLE, other data", Lz77Rle.Data);
            AppSettings.Load();
            // The addresses of the tables have to be right before a list or a page looks at the ROM.
            GameTables.Attach(HexTools.Core.RomDocument.Current);
            Definitions.Load();
            HexTools.Wpf.ListOrder.Load = AppSettings.LoadOrder;
            HexTools.Wpf.ListOrder.Save = AppSettings.SaveOrder;
            AddressBook.Attach(HexTools.Core.RomDocument.Current);
            NewEntries.Connect();
            HexTools.Wpf.RecordPage.IsManual = () => AppSettings.Current.DataManagement == HexTools.Core.DataManagement.Manual;
            LevelTables.Attach(HexTools.Core.RomDocument.Current);
            ThemeManager.Apply(AppSettings.Current.Theme);

            MainWindow = new MainWindow();
            MainWindow.Show();
        }

        /// <summary>A bug in one place should not cost the user the unsaved ROM.</summary>
        private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            string log = Path.Combine(Path.GetTempPath(), "DBZ LotSS Editor error.txt");
            try { File.AppendAllText(log, $"{DateTime.Now}\r\n{e.Exception}\r\n\r\n"); }
            catch (IOException) { }
            // The page did not expect that a change can be refused. It is loaded again anyway.
            if ((MainWindow as MainWindow)?.IsRefusing == true)
            {
                e.Handled = true;
                return;
            }
            if (MainWindow == null || !MainWindow.IsLoaded)
            {
                MessageBox.Show(e.Exception.Message, "DBZ LotSS Editor", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
            else Dialog.Error(MainWindow, "Something went wrong", $"{e.Exception.Message}\n\nYour ROM is still open. Details are in {log}");
            e.Handled = true;
        }
    }
}
