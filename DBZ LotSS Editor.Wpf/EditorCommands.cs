using System.Windows.Input;

namespace DBZ_LotSS_Editor
{
    public static class EditorCommands
    {
        public static readonly RoutedUICommand Reload = Create("Reload", Key.R, ModifierKeys.Control);
        public static readonly RoutedUICommand ShowFile = Create("Show in folder", Key.O, ModifierKeys.Alt);
        public static readonly RoutedUICommand ShowDefinitions = Create("Show definition files", Key.O, ModifierKeys.Alt | ModifierKeys.Shift);

        // Not ApplicationCommands.Undo, because text boxes take that for themselves.
        public static readonly RoutedUICommand Undo = Create("Undo", Key.Z, ModifierKeys.Control);
        public static readonly RoutedUICommand Redo = Create("Redo", Key.Y, ModifierKeys.Control);
        public static readonly RoutedUICommand FontTable = Create("Font table", Key.F3);
        public static readonly RoutedUICommand DataEditor = Create("Data editor", Key.F4);
        public static readonly RoutedUICommand Graphics = Create("Graphics viewer", Key.F5);
        public static readonly RoutedUICommand History = Create("History", Key.F6);
        public static readonly RoutedUICommand Preferences = Create("Preferences", Key.P, ModifierKeys.Control);
        public static readonly RoutedUICommand About = Create("About", Key.F1);
        public static readonly RoutedUICommand NextPage = Create("Next page");
        public static readonly RoutedUICommand PreviousPage = Create("Previous page");

        private static RoutedUICommand Create(string text, Key key = Key.None, ModifierKeys modifiers = ModifierKeys.None)
        {
            var command = new RoutedUICommand(text, text.Replace(" ", ""), typeof(EditorCommands));
            if (key != Key.None) command.InputGestures.Add(new KeyGesture(key, modifiers));
            return command;
        }
    }
}
