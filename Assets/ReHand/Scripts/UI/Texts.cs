using UnityEngine;

namespace ReHand.UI
{
    /// <summary>Every string the participant sees, in one place. Add new on-screen text here, not in the screens.</summary>
    public static class Texts
    {
        // Buttons
        public const string Ok = "OK";
        public const string Continue = "Continue";
        public const string TryAgain = "Try again";

        // Stations, as they appear in "Go to the ..."
        public const string DiningTable = "dining table";
        public const string Hallway = "hallway";
        public const string Bathroom = "bathroom";
        public const string Kitchen = "kitchen";

        public static string GoToStation(string station) => $"Go to the {station}";

        // Sorting
        public const string SortTitle = "Sorting exercise";
        public const string SortInstruction = "Put every object where it belongs.\nThe blue shapes show the places.";

        // Grasping, above the object
        public const string GraspDrink = "Take a sip,\nthen put the glass back";
        public const string GraspSpoon = "Put the spoon\nin the pot";
        public const string GraspApple = "Put the apple\nin the bowl";
        public const string GraspTeaBox = "Put the tea box\non the tray";
        public const string GraspToothpaste = "Put the toothpaste\nin the cup";
        public const string GraspTap = "Turn the water on,\nthen off again";

        // Calibration
        public const string CalibrationTitle = "Your reach";
        public const string CalibrationCheckTitle = "All good?";

        public static string CalibrationInstruction(int percent) =>
            $"Stretch your arm straight in front of you and hold it for 3 seconds.\n{percent}%";

        public static string CalibrationReach(float meters) => $"We measured your reach: {Mathf.RoundToInt(meters * 100f)} cm.\nBring your arm back, then press a button.";
    }
}
