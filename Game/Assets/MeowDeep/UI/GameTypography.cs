using UnityEngine;

namespace MeowDeep
{
    public static class GameTypography
    {
        static Font font;

        public static Font Font => font ? font : font = Resources.Load<Font>("Forum-Regular");
    }
}
