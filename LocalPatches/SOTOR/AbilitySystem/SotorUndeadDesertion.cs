using System;

namespace SOTOR.AbilitySystem
{

    public static class SotorUndeadDesertion
    {

        public struct Line
        {
            public int Number;
            public int Wounded;
            public bool IsHero;
            public bool IsUndead;
        }

        public static int Rebalance(Line[] members, int[] desertTotal, int[] desertWounded, float undeadRate)
        {
            if (members == null || desertTotal == null || desertWounded == null) return 0;
            int n = members.Length;

            int owed = 0;
            for (int i = 0; i < n; i++)
            {
                if (members[i].IsUndead && desertTotal[i] > 0) owed += desertTotal[i];
            }
            if (owed == 0) return 0;

            int substituted = 0;
            for (int i = n - 1; i >= 0 && substituted < owed; i--)
            {
                if (members[i].IsHero || members[i].IsUndead) continue;
                int availTotal = members[i].Number - desertTotal[i];
                if (availTotal <= 0) continue;
                int availWounded = Math.Max(0, members[i].Wounded - desertWounded[i]);

                int take = Math.Min(availTotal, owed - substituted);
                int takeWounded = Math.Min(take, availWounded);
                desertTotal[i] += take;
                desertWounded[i] += takeWounded;
                substituted += take;
            }

            int stillOwed = owed - substituted;
            int undeadGo = stillOwed > 0 ? (int)Math.Ceiling(stillOwed * Math.Max(0f, Math.Min(1f, undeadRate))) : 0;
            int spare = owed - undeadGo;

            int spared = 0;
            for (int i = 0; i < n && spared < spare; i++)
            {
                if (!members[i].IsUndead || desertTotal[i] <= 0) continue;
                int s = Math.Min(spare - spared, desertTotal[i]);
                int healthyPicked = desertTotal[i] - desertWounded[i];
                int healthySpared = Math.Min(s, healthyPicked);
                desertTotal[i] -= s;
                desertWounded[i] -= s - healthySpared;
                spared += s;
            }
            return spared;
        }
    }
}
