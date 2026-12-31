using SpaceJunkyard.Presentation.App;

namespace SpaceJunkyard.Presentation.Yard
{
    internal static class YardBalanceMode
    {
        internal enum Visibility
        {
            Tools,
            Always,
            Off
        }

        internal const string Key = "SpaceJunkyard.Balance";

        internal static Visibility Read()
        {
            var saved = (Visibility)Preferences.Store.GetInt(Key, (int)Visibility.Tools);
            return saved is Visibility.Always or Visibility.Off ? saved : Visibility.Tools;
        }

        internal static Visibility Next(Visibility mode)
        {
            return mode switch
            {
                Visibility.Tools => Visibility.Always,
                Visibility.Always => Visibility.Off,
                _ => Visibility.Tools
            };
        }

        internal static void Store(Visibility mode)
        {
            Preferences.Store.SetInt(Key, (int)mode);
            Preferences.Store.Save();
        }

        internal static bool Shows(Visibility mode, bool building)
        {
            return mode == Visibility.Always || mode == Visibility.Tools && building;
        }
    }
}
