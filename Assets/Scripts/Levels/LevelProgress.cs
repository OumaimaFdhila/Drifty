using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// Saved career progress: which levels are unlocked and the best finish on each.
    /// Finishing on the podium (top 3) unlocks the next level.
    /// </summary>
    public static class LevelProgress
    {
        public const int PodiumPositions = 3;
        public const string MainMenuScene = "MainMenu";

        private const string UnlockedKey = "Drifty_UnlockedLevels";
        private const string BestKeyPrefix = "Drifty_BestPosition_";
        private const string BestTimeKeyPrefix = "Drifty_BestTime_";

        public static int LevelCount => LevelCatalog.Count;

        /// <summary>Number of unlocked levels (always at least 1).</summary>
        public static int UnlockedCount => Mathf.Clamp(PlayerPrefs.GetInt(UnlockedKey, 1), 1, LevelCount);

        public static string SceneName(int levelIndex) => $"Level{levelIndex + 1:00}";

        public static bool IsUnlocked(int levelIndex) => levelIndex >= 0 && levelIndex < UnlockedCount;

        /// <summary>Best finishing position for a level (1-based), or 0 if never finished.</summary>
        public static int BestPosition(int levelIndex) => PlayerPrefs.GetInt(BestKeyPrefix + levelIndex, 0);

        public static float BestTime(int levelIndex) => PlayerPrefs.GetFloat(BestTimeKeyPrefix + levelIndex, 0f);

        public static int TrophyCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < LevelCount; i++)
                {
                    int best = BestPosition(i);
                    if (best >= 1 && best <= PodiumPositions) count++;
                }
                return count;
            }
        }

        /// <summary>Stores a race result. Returns true if this result unlocked a new level.</summary>
        public static bool RecordResult(int levelIndex, int position, float raceTime)
        {
            int best = BestPosition(levelIndex);
            if (best == 0 || position < best)
            {
                PlayerPrefs.SetInt(BestKeyPrefix + levelIndex, position);
            }

            float bestTime = BestTime(levelIndex);
            if (bestTime <= 0f || raceTime < bestTime)
            {
                PlayerPrefs.SetFloat(BestTimeKeyPrefix + levelIndex, raceTime);
            }

            bool unlockedNew = false;
            if (position <= PodiumPositions && levelIndex + 1 < LevelCount && UnlockedCount <= levelIndex + 1)
            {
                PlayerPrefs.SetInt(UnlockedKey, levelIndex + 2);
                unlockedNew = true;
            }

            PlayerPrefs.Save();
            return unlockedNew;
        }

        public static void UnlockAll()
        {
            PlayerPrefs.SetInt(UnlockedKey, LevelCount);
            PlayerPrefs.Save();
        }

        public static void ResetAll()
        {
            PlayerPrefs.DeleteKey(UnlockedKey);
            for (int i = 0; i < LevelCount; i++)
            {
                PlayerPrefs.DeleteKey(BestKeyPrefix + i);
                PlayerPrefs.DeleteKey(BestTimeKeyPrefix + i);
            }
            PlayerPrefs.Save();
        }

        public static string Ordinal(int position)
        {
            switch (position)
            {
                case 1: return "1ST";
                case 2: return "2ND";
                case 3: return "3RD";
                default: return position + "TH";
            }
        }

        public static Color PositionColor(int position)
        {
            switch (position)
            {
                case 1: return new Color(1f, 0.82f, 0.18f);
                case 2: return new Color(0.82f, 0.88f, 0.96f);
                case 3: return new Color(0.94f, 0.58f, 0.30f);
                default: return Color.white;
            }
        }
    }
}
