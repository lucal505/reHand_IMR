namespace ReHand.UI
{
    /// <summary>Every string the participant sees, in one place. Add new on-screen text here, not in the screens.</summary>
    public static class Texts
    {
        // Buttons
        public const string Ok = "OK";

        // Stations, as they appear in "Go to the ..."
        public const string DiningTable = "dining table";
        public const string Hallway = "hallway";
        public const string Bathroom = "bathroom";
        public const string Kitchen = "kitchen";

        public static string GoToStation(string station) => $"Go to the {station}";
    }
}
