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
        public const string Yes = "Yes";
        public const string ContinueNow = "Continue now";
        public const string NeedLonger = "I need longer";

        // Session
        public const string WelcomeTitle = "Welcome";
        public const string WelcomeQuestion = "Can you read this clearly?";
        public const string ModeTitle = "Get ready";
        public const string UseHands = "Put the controllers on the table and show your hands.";
        public const string UseControllers = "Pick up both controllers.";
        public const string PutControllersDown = "Put the controllers down";
        public const string PutControllersDownBody = "Show your hands to continue the exercise.";
        public const string PickUpControllers = "Pick up both controllers";
        public const string PickUpControllersBody = "The exercise continues when you hold them.";
        public const string RestTitle = "Take a break";
        public const string RestLonger = "Take all the time you need.";
        public const string ThankYouTitle = "Thank you";
        public const string ThankYou = "You can take off the headset.";

        public static string RestCountdown(int seconds) => $"The next exercise starts in {seconds} s.";

        // Stations, as they appear in "Go to the ..."
        public const string DiningTable = "dining table";
        public const string Hallway = "hallway";
        public const string Bathroom = "bathroom";
        public const string Kitchen = "kitchen";

        public static string GoToStation(string station) => $"Go to the {station}";

        public static string PartTitle(int part, bool hands) => $"Part {part} of 2: {(hands ? "hands" : "controllers")}";

        public static string PartBody(int part, bool hands) =>
            (part == 1 ? "You will do the exercises" : "Now you will do the same exercises again, this time")
            + (hands ? " with your bare hands." : " with the controllers.");

        // Shown for a few seconds before each exercise
        public const string ReachTitle = "Next: reaching";
        public const string ReachDescription = "You will be moved to different objects in the house.\nTouch the one that lights up.";
        public const string SortNextTitle = "Next: tidying the kitchen";
        public const string GraspTitle = "Next: everyday tasks";
        public const string GraspDescription = "Pick up and use objects at the table and in the bathroom.\nThe sign above each object tells you what to do.";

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
