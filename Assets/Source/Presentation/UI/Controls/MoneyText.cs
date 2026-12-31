namespace SpaceJunkyard.Presentation.UI.Controls
{
    internal static class MoneyText
    {
        internal static string Dollars(long amount)
        {
            return amount < 0 ? $"-${-amount}" : $"${amount}";
        }
    }
}
