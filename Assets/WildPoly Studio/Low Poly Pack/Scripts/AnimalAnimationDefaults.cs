using System.Collections.Generic;

namespace WildPoly.AnimatedAnimals
{
    public static class AnimalAnimationDefaults
    {
        private static readonly HashSet<string> WalkDefaultAnimals = new()
        {
            "SeaTurtle_1",
            "SeaTurtle_1_Baby",
            "SeaTurtle_2",
            "SeaTurtle_2_Baby"
        };

        public static bool UsesWalkingAsDefault(string animalName)
        {
            return !string.IsNullOrEmpty(animalName) && WalkDefaultAnimals.Contains(animalName);
        }
    }
}
