using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// The 10 career levels: track layout, environment and opponents.
    /// Change a recipe here, then run "Drifty/Bake All Levels" to regenerate the level scenes.
    /// Every track starts with a long straight (start line at 60 m, grid behind it); the baker closes the loop.
    /// </summary>
    public static class LevelCatalog
    {
        private static LevelDesign[] _levels;

        public static int Count => All.Length;
        public static LevelDesign Get(int index) => All[Mathf.Clamp(index, 0, All.Length - 1)];

        public static LevelDesign[] All => _levels ??= new[]
        {
            CloudCircuit(),
            SunsetCanyon(),
            CoralCoast(),
            PineValley(),
            DuneRally(),
            FrostPeaks(),
            NeonNights(),
            MagmaRun(),
            SugarRush(),
            StarlightFinale()
        };

        // =====================================================================
        // Levels
        // =====================================================================

        private static LevelDesign CloudCircuit() => new LevelDesign
        {
            Name = "Cloud Circuit",
            Laps = 3,
            BotCount = 3,
            BotSkill = 0.3f,
            RoadWidth = 22f,
            Seed = 11,
            BotCars = new[] { "Hatchback", "Taxi", "Sedan" },
            BotNames = new[] { "Zippy", "Comet", "Sparky" },
            Theme = SkyIslandsTheme(),
            Track = new TrackRecipe()
                .Straight(110f)
                .Right(90f, 45f, 2f).Straight(40f, 3f).Boost(-5f)
                .Right(45f, 50f).Straight(20f).Left(45f, 50f)
                .Right(90f, 40f, 2f)
                .Straight(30f).Jump(16f, 2f, 1.2f).Straight(60f, -2f)
                .Right(50f, 50f, -2f).Left(50f, 50f)
                .Right(90f, 42f, -2f)
                .Flex(10f).Boost(5f)
                .Right(90f, 45f)
                .Flex(20f)
        };

        private static LevelDesign SunsetCanyon() => new LevelDesign
        {
            Name = "Sunset Canyon",
            Laps = 2,
            BotCount = 4,
            BotSkill = 0.4f,
            RoadWidth = 21f,
            Seed = 22,
            BotCars = new[] { "Muscle", "Pickup", "Hatchback", "Taxi" },
            BotNames = new[] { "Rex", "Dusty", "Blaze", "Jinx" },
            Theme = SunsetCanyonTheme(),
            Track = new TrackRecipe()
                .Straight(110f)
                .Right(90f, 50f, 3f).Straight(60f, 3f)
                .Left(40f, 50f).Right(40f, 50f).Straight(30f)
                .Right(90f, 45f, 2f)
                .Flex(10f)
                .Keyhole(loopLeft: false, turnRadius: 22f, loopRadius: 28f, legLength: 34f, drop: 10f)
                .Right(90f, 42f, -2f)
                .Esses(firstRight: true, count: 3, angle: 45f, radius: 42f)
                .Left(45f, 45f).Boost(4f)
                .Flex(10f)
                .Right(90f, 45f)
                .Straight(30f)
        };

        private static LevelDesign CoralCoast() => new LevelDesign
        {
            Name = "Coral Coast",
            Laps = 2,
            BotCount = 4,
            BotSkill = 0.48f,
            RoadWidth = 21f,
            Seed = 33,
            BotCars = new[] { "Roadster", "Muscle", "Taxi", "Pickup" },
            BotNames = new[] { "Marlin", "Coral", "Breeze", "Tiki" },
            Theme = TropicalTheme(),
            Track = new TrackRecipe()
                .Straight(110f)
                .Left(60f, 55f, 2f).Right(150f, 45f, 3f)
                .Straight(30f).Jump(16f, 2.5f, 1.4f).Straight(50f).Jump(18f, 3f, 1.5f).Straight(60f)
                .Right(90f, 40f, -2f)
                .Flex(10f)
                .Keyhole(loopLeft: true, turnRadius: 22f, loopRadius: 28f, legLength: 30f, drop: 10f)
                .Right(90f, 42f, 2f)
                .Straight(30f).Boost(0f)
                .Esses(firstRight: false, count: 2, angle: 50f, radius: 45f)
                .Flex(10f)
                .Right(90f, 45f)
                .Straight(20f)
        };

        private static LevelDesign PineValley() => new LevelDesign
        {
            Name = "Pine Valley",
            Laps = 2,
            BotCount = 5,
            BotSkill = 0.55f,
            RoadWidth = 20f,
            Seed = 44,
            BotCars = new[] { "Pickup", "SUV", "Muscle", "Roadster", "Hatchback" },
            BotNames = new[] { "Timber", "Moose", "Ranger", "Fern", "Bolt" },
            Theme = ForestTheme(),
            Track = new TrackRecipe()
                .Straight(110f)
                .Right(90f, 45f, 4f).Straight(30f, 4f)
                .Left(90f, 40f, 3f).Straight(20f, 2f)
                .Right(90f, 40f, 2f)
                .Flex(10f)
                .Right(90f, 40f).Straight(40f)
                .Helix(turnRight: true, radius: 34f, drop: 13f)
                .Straight(15f)
                .Right(90f, 40f, -2f)
                .Straight(20f).Boost(-6f)
                .Esses(firstRight: false, count: 3, angle: 50f, radius: 38f)
                .Right(50f, 45f).Straight(20f)
                .Right(90f, 42f)
                .Flex(10f)
        };

        private static LevelDesign DuneRally() => new LevelDesign
        {
            Name = "Dune Rally",
            Laps = 3,
            BotCount = 5,
            BotSkill = 0.62f,
            RoadWidth = 21f,
            Seed = 55,
            BotCars = new[] { "Pickup", "Muscle 2", "Roadster", "Taxi", "SUV" },
            BotNames = new[] { "Sandstorm", "Cobra", "Scorpio", "Mirage", "Dune" },
            Theme = DesertTheme(),
            Track = new TrackRecipe()
                .Straight(145f)
                .Right(45f, 60f, 2f)
                .Straight(30f).Jump(20f, 3f, 1.6f).Straight(55f)
                .Right(135f, 50f)
                .Flex(10f)
                .Keyhole(loopLeft: true, turnRadius: 24f, loopRadius: 30f, legLength: 36f, drop: 11f)
                .Right(60f, 50f)
                .Straight(15f).Jump(18f, 2f, 1.4f).Straight(40f)
                .Right(30f, 50f).Boost(-5f)
                .Flex(10f)
                .Right(90f, 45f)
                .Straight(10f)
        };

        private static LevelDesign FrostPeaks() => new LevelDesign
        {
            Name = "Frost Peaks",
            Laps = 2,
            BotCount = 5,
            BotSkill = 0.68f,
            RoadWidth = 20f,
            Seed = 66,
            BotCars = new[] { "SUV", "Police Sedan", "Muscle", "Roadster", "Pickup" },
            BotNames = new[] { "Frosty", "Glacier", "Yeti", "Blizzard", "Aurora" },
            Theme = SnowTheme(),
            Track = new TrackRecipe()
                .Straight(110f)
                .Right(90f, 35f, 3f)
                .Left(170f, 26f, 3f)
                .Right(170f, 26f, 3f)
                .Straight(20f, 2f).Jump(18f, 2f, 1.4f).Straight(30f)
                .Flex(10f)
                .Right(90f, 40f)
                .Straight(70f)
                .Keyhole(loopLeft: true, turnRadius: 20f, loopRadius: 26f, legLength: 30f, drop: 10f)
                .Right(90f, 40f)
                .Helix(turnRight: false, radius: 32f, drop: 12f)
                .Straight(10f)
                .Right(90f, 40f).Boost(0f)
                .Flex(10f)
        };

        private static LevelDesign NeonNights() => new LevelDesign
        {
            Name = "Neon Nights",
            Laps = 2,
            BotCount = 5,
            BotSkill = 0.75f,
            RoadWidth = 20f,
            Seed = 77,
            BotCars = new[] { "Police Sports", "Muscle 2", "Taxi", "Police Muscle", "Roadster" },
            BotNames = new[] { "Neon", "Glitch", "Pulse", "Vortex", "Static" },
            Theme = NeonCityTheme(),
            Track = new TrackRecipe()
                .Straight(110f)
                .Right(90f, 40f, 4f)
                .Straight(30f).Jump(16f, 2f, 1.4f).Straight(50f)
                .Flex(10f)
                .Right(90f, 40f).Straight(40f)
                .Helix(turnRight: true, radius: 34f, drop: 13f)
                .Straight(20f)
                .Right(90f, 40f)
                .Esses(firstRight: true, count: 3, angle: 55f, radius: 36f)
                .Left(55f, 40f)
                .Straight(30f).Boost(0f)
                .Right(90f, 42f)
                .Flex(10f)
        };

        private static LevelDesign MagmaRun() => new LevelDesign
        {
            Name = "Magma Run",
            Laps = 3,
            BotCount = 5,
            BotSkill = 0.82f,
            RoadWidth = 20f,
            Seed = 88,
            BotCars = new[] { "Muscle 2", "Police Muscle", "Roadster", "Muscle", "Police Sports" },
            BotNames = new[] { "Inferno", "Ember", "Magma", "Cinder", "Ash" },
            Theme = VolcanoTheme(),
            Track = new TrackRecipe()
                .Straight(110f)
                .Right(90f, 40f, 3f)
                .Keyhole(loopLeft: true, turnRadius: 22f, loopRadius: 28f, legLength: 30f, drop: 10f)
                .Right(90f, 36f).Boost(5f)
                .Flex(10f)
                .Right(90f, 36f)
                .Left(160f, 28f, 2f).Right(160f, 28f)
                .Straight(20f).Jump(18f, 2f, 1.4f).Straight(30f).Jump(20f, 3f, 1.6f).Straight(45f)
                .Flex(10f)
                .Right(90f, 40f)
                .Straight(10f)
        };

        private static LevelDesign SugarRush() => new LevelDesign
        {
            Name = "Sugar Rush",
            Laps = 2,
            BotCount = 5,
            BotSkill = 0.88f,
            RoadWidth = 20f,
            Seed = 99,
            BotCars = new[] { "Roadster", "Police Sports", "Hatchback", "Muscle 2", "Taxi" },
            BotNames = new[] { "Gumdrop", "Taffy", "Sprinkles", "Fizz", "Candy" },
            Theme = CandyTheme(),
            Track = new TrackRecipe()
                .Straight(110f)
                .Esses(firstRight: true, count: 4, angle: 60f, radius: 34f, risePerTurn: 1.5f)
                .Right(90f, 40f).Straight(40f)
                .Right(90f, 40f)
                .Helix(turnRight: false, radius: 32f, drop: 12f, shortcut: false)
                .Keyhole(loopLeft: true, turnRadius: 22f, loopRadius: 26f, legLength: 30f, drop: 9f)
                .Right(90f, 40f).Boost(-5f)
                .Flex(10f)
                .Right(90f, 40f)
                .Flex(10f)
        };

        private static LevelDesign StarlightFinale() => new LevelDesign
        {
            Name = "Starlight Finale",
            Laps = 2,
            BotCount = 5,
            BotSkill = 0.95f,
            RoadWidth = 20f,
            Seed = 1010,
            BotCars = new[] { "Police Sports", "Police Muscle", "Muscle 2", "Roadster", "Muscle" },
            BotNames = new[] { "Nova", "Orion", "Quasar", "Nebula", "Vega" },
            Theme = CosmosTheme(),
            Track = new TrackRecipe()
                .Straight(110f)
                .Right(90f, 42f, 4f)
                .Straight(20f).Jump(18f, 2.5f, 1.5f).Straight(55f)
                .Left(30f, 60f).Right(30f, 60f)
                .Flex(10f)
                .Right(90f, 40f).Straight(40f)
                .Helix(turnRight: true, radius: 34f, drop: 13f)
                .Straight(10f)
                .Right(90f, 40f)
                .Keyhole(loopLeft: true, turnRadius: 22f, loopRadius: 28f, legLength: 30f, drop: 10f)
                .Esses(firstRight: true, count: 3, angle: 50f, radius: 36f)
                .Left(50f, 36f).Boost(-4f)
                .Right(90f, 40f)
                .Flex(10f)
        };

        // =====================================================================
        // Themes
        // =====================================================================

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString("#" + hex, out Color c) ? c : Color.magenta;

        private static EnvironmentTheme SkyIslandsTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.SkyIslands,
            skyTop = Hex("1C73EB"), skyMid = Hex("5CC2FA"), skyHorizon = Hex("D9F2FF"), skyGround = Hex("8FB4D9"),
            fog = Hex("BFE3FF"), fogStart = 160f, fogEnd = 700f,
            lightColor = Hex("FFF6E0"), lightIntensity = 2f, lightAngles = new Vector2(48f, -32f),
            ambientSky = Hex("73B8F5"), ambientEquator = Hex("C7E1F5"), ambientGround = Hex("8CA0B8"),
            ground = Hex("EAF4FF"), groundHeight = -60f,
            propA = Hex("6CCB4C"), propB = Hex("9A7B5C"), propC = Hex("FFFFFF"), pillar = Hex("E8EEF8")
        };

        private static EnvironmentTheme SunsetCanyonTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.SunsetCanyon,
            skyTop = Hex("3B2A80"), skyMid = Hex("E2577A"), skyHorizon = Hex("FFB35C"), skyGround = Hex("7A3B2E"),
            sun = Hex("FFE2A8"), cloud = Hex("FFD1B0"), cloudShadow = Hex("E08A8A"),
            fog = Hex("F59A6B"), fogStart = 140f, fogEnd = 620f,
            lightColor = Hex("FFC38A"), lightIntensity = 1.8f, lightAngles = new Vector2(24f, -60f),
            ambientSky = Hex("B0609A"), ambientEquator = Hex("F0A070"), ambientGround = Hex("6A3020"),
            sideWall = Hex("F6E2CF"), underside = Hex("5A2A2A"),
            ground = Hex("B5583D"), groundHeight = -55f,
            propA = Hex("C4553A"), propB = Hex("E68A4A"), propC = Hex("8A3A2A"), pillar = Hex("E9C9A8")
        };

        private static EnvironmentTheme TropicalTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.TropicalSea,
            skyTop = Hex("0F8FE0"), skyMid = Hex("4FD3F5"), skyHorizon = Hex("DFFAFF"), skyGround = Hex("1E7FA3"),
            fog = Hex("A6ECFF"), fogStart = 160f, fogEnd = 700f,
            lightColor = Hex("FFF8E6"), lightIntensity = 2.1f, lightAngles = new Vector2(55f, 20f),
            ambientSky = Hex("6CCFF5"), ambientEquator = Hex("C9F2FF"), ambientGround = Hex("2E8FA8"),
            curbA = Hex("FF5A5A"), sideWall = Hex("FFFFFF"), underside = Hex("1C5F80"),
            ground = Hex("1FB5C9"), groundHeight = -38f,
            propA = Hex("F5DE9E"), propB = Hex("2FBF5A"), propC = Hex("9B6B3E"), pillar = Hex("F4F1E6")
        };

        private static EnvironmentTheme ForestTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.PineForest,
            skyTop = Hex("2F86D6"), skyMid = Hex("8CCBEA"), skyHorizon = Hex("E8F6E8"), skyGround = Hex("3E6B3A"),
            fog = Hex("CDE8D6"), fogStart = 150f, fogEnd = 650f,
            lightColor = Hex("FFF1D6"), lightIntensity = 2f, lightAngles = new Vector2(45f, -120f),
            ambientSky = Hex("88BFE0"), ambientEquator = Hex("C8E6C8"), ambientGround = Hex("4A6B3A"),
            sideWall = Hex("EDE6D6"), underside = Hex("3A4A3A"),
            ground = Hex("4E9A3E"), groundHeight = -42f,
            propA = Hex("2E7D3A"), propB = Hex("6B4A2E"), propC = Hex("5FAE4A"), pillar = Hex("8B6A4A")
        };

        private static EnvironmentTheme DesertTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.DesertDunes,
            skyTop = Hex("2E7FD9"), skyMid = Hex("9AD0F0"), skyHorizon = Hex("FFE9B8"), skyGround = Hex("C99A5B"),
            cloudCoverage = 0.72f,
            fog = Hex("F5DDB0"), fogStart = 150f, fogEnd = 680f,
            lightColor = Hex("FFE7B8"), lightIntensity = 2.2f, lightAngles = new Vector2(60f, 40f),
            ambientSky = Hex("8CC0E8"), ambientEquator = Hex("F5D8A8"), ambientGround = Hex("A87A48"),
            curbA = Hex("FF8A1E"), sideWall = Hex("F8E6C4"), underside = Hex("7A5230"),
            ground = Hex("E3B26A"), groundHeight = -42f,
            propA = Hex("E8B96A"), propB = Hex("4E9A52"), propC = Hex("D9A05A"), pillar = Hex("E8CFA0")
        };

        private static EnvironmentTheme SnowTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.SnowPeaks,
            skyTop = Hex("3C6FB8"), skyMid = Hex("A8CFF0"), skyHorizon = Hex("F2F8FF"), skyGround = Hex("9FB4CC"),
            fog = Hex("E6F0FA"), fogStart = 120f, fogEnd = 560f,
            lightColor = Hex("FFFFFF"), lightIntensity = 1.9f, lightAngles = new Vector2(38f, 150f),
            ambientSky = Hex("9CC2EC"), ambientEquator = Hex("E2EEFA"), ambientGround = Hex("A8B8CC"),
            asphalt = Hex("2A3140"), curbA = Hex("3A7BFF"), sideWall = Hex("F4F8FF"), underside = Hex("5A6A84"),
            ground = Hex("EEF4FA"), groundHeight = -48f,
            propA = Hex("F7FBFF"), propB = Hex("7D8DA6"), propC = Hex("2F6B4E"), pillar = Hex("C9D6E6")
        };

        private static EnvironmentTheme NeonCityTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.NeonCity,
            skyTop = Hex("0B0626"), skyMid = Hex("3A1466"), skyHorizon = Hex("E0459C"), skyGround = Hex("120A26"),
            sun = Hex("FF7AD9"), cloud = Hex("5A3A8A"), cloudShadow = Hex("2A1A4A"), cloudCoverage = 0.74f,
            fog = Hex("3A1659"), fogStart = 90f, fogEnd = 560f,
            lightColor = Hex("B8A6FF"), lightIntensity = 1.3f, lightAngles = new Vector2(50f, -40f),
            ambientSky = Hex("6A3AA8"), ambientEquator = Hex("A0408A"), ambientGround = Hex("20103A"),
            asphalt = Hex("1B1830"), lane = Hex("262140"), sideWall = Hex("2A2450"), underside = Hex("120E24"),
            curbA = Hex("FF3FB5"), curbB = Hex("2FF3FF"), centerLine = Hex("2FF3FF"),
            ground = Hex("100C22"), groundHeight = -62f,
            propA = Hex("1E1B3A"), propB = Hex("2FF3FF"), propC = Hex("FF3FB5"), pillar = Hex("2A2450")
        };

        private static EnvironmentTheme VolcanoTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.Volcano,
            skyTop = Hex("1A0A0A"), skyMid = Hex("6B1E12"), skyHorizon = Hex("FF7A2E"), skyGround = Hex("2A0E08"),
            sun = Hex("FFB070"), cloud = Hex("5A2A22"), cloudShadow = Hex("2A1010"), cloudCoverage = 0.6f,
            fog = Hex("8A2E14"), fogStart = 100f, fogEnd = 580f,
            lightColor = Hex("FFB07A"), lightIntensity = 1.6f, lightAngles = new Vector2(35f, 70f),
            ambientSky = Hex("7A2A1A"), ambientEquator = Hex("C05020"), ambientGround = Hex("3A1008"),
            asphalt = Hex("2A2426"), lane = Hex("342C2E"), sideWall = Hex("3A3030"), underside = Hex("1A1414"),
            curbA = Hex("FF6A1A"), curbB = Hex("1A1414"), centerLine = Hex("FFB020"),
            ground = Hex("FF4A0A"), groundHeight = -48f,
            propA = Hex("2B2324"), propB = Hex("FF5A14"), propC = Hex("5A4A48"), pillar = Hex("3A3030")
        };

        private static EnvironmentTheme CandyTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.CandyClouds,
            skyTop = Hex("B565E8"), skyMid = Hex("F79AD3"), skyHorizon = Hex("FFE3F3"), skyGround = Hex("D98AC4"),
            sun = Hex("FFF5C0"), cloud = Hex("FFFFFF"), cloudShadow = Hex("F5B5E0"),
            fog = Hex("FFD1EC"), fogStart = 150f, fogEnd = 650f,
            lightColor = Hex("FFF0FA"), lightIntensity = 2f, lightAngles = new Vector2(50f, -20f),
            ambientSky = Hex("D890E8"), ambientEquator = Hex("FFC8E8"), ambientGround = Hex("C080B0"),
            asphalt = Hex("5A3E7A"), lane = Hex("6A4A8C"), sideWall = Hex("FFF2FA"), underside = Hex("C77DD6"),
            curbA = Hex("FF6AB8"), curbB = Hex("FFFFFF"), centerLine = Hex("FFE45C"),
            ground = Hex("FFE0F2"), groundHeight = -58f,
            propA = Hex("FF7AC0"), propB = Hex("7DF2C8"), propC = Hex("FFE45C"), pillar = Hex("FFF2FA")
        };

        private static EnvironmentTheme CosmosTheme() => new EnvironmentTheme
        {
            style = EnvironmentStyle.Cosmos,
            skyTop = Hex("02030C"), skyMid = Hex("120E3A"), skyHorizon = Hex("3E2A8C"), skyGround = Hex("050510"),
            sun = Hex("FFE8B0"), cloud = Hex("3A2A6A"), cloudShadow = Hex("1A1240"), cloudCoverage = 0.8f,
            fog = Hex("1A1440"), fogStart = 260f, fogEnd = 1100f,
            lightColor = Hex("D6E2FF"), lightIntensity = 1.7f, lightAngles = new Vector2(42f, -70f),
            ambientSky = Hex("4A3A9A"), ambientEquator = Hex("3A2A70"), ambientGround = Hex("10102A"),
            asphalt = Hex("1C2036"), lane = Hex("262B48"), sideWall = Hex("3A3F66"), underside = Hex("14172A"),
            curbA = Hex("7AF0FF"), curbB = Hex("FFFFFF"), centerLine = Hex("FFD84A"),
            ground = Color.black, groundHeight = -1000f,
            propA = Hex("6E6A80"), propB = Hex("7AF0FF"), propC = Hex("FF8A5C"), pillar = Hex("3A3F66")
        };
    }
}
