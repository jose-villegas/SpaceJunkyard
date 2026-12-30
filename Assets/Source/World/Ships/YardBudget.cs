using Unity.Mathematics;

namespace SpaceJunkyard.World.Ships
{
    // What a visit to the yard may spend. Parts already on the ship count towards a new design but never turn into cash.
    internal readonly struct YardBudget
    {
        private readonly long _cash;
        private readonly int _credit;

        internal YardBudget(long cash, int credit = 0)
        {
            _cash = cash;
            _credit = credit;
        }

        internal long Cost(int price)
        {
            return math.max(0, price - _credit);
        }

        internal long Left(int price)
        {
            return _cash - Cost(price);
        }

        // Zero or less when the design is affordable. What costs nothing is, even in debt.
        internal long Over(int price)
        {
            var cost = Cost(price);
            return cost > 0 ? cost - _cash : 0;
        }
    }
}
