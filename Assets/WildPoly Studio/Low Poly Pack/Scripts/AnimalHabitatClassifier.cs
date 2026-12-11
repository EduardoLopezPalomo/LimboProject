using System.Collections.Generic;

namespace WildPoly.AnimatedAnimals
{
    public static class AnimalHabitatClassifier
    {
        private static readonly HashSet<string> AquaticAnimals = new()
        {
            "Axolotl",
            "Dolphin",
            "Orca",
            "SeaTurtle_1",
            "SeaTurtle_1_Baby",
            "SeaTurtle_2",
            "SeaTurtle_2_Baby",
            "Shark",
            "Stingray"
        };

        private static readonly HashSet<string> AerialAnimals = new()
        {
            "Bird_1",
            "Bird_2",
            "Bird_3",
            "Bird_4",
            "Bird_5",
            "Bird_6",
            "Bird_7",
            "Bird_8",
            "Crow",
            "Crow_Baby",
            "Eagle",
            "Harpia",
            "Owl_2",
            "Owl_3",
            "Toucan",
            "Volture"
        };

        private static readonly HashSet<string> DemoExcludedAnimals = new()
        {
            "Bat",
            "Eagle_Baby"
        };

        public static bool IsIncludedInDemo(string animalName)
        {
            return !DemoExcludedAnimals.Contains(animalName);
        }

        public static bool IsIncludedInDemo(Creature creature)
        {
            if (creature == null)
                return false;

            var animalName = creature.name;
            if (animalName.StartsWith("SO_"))
                animalName = animalName.Substring(3);

            return IsIncludedInDemo(animalName);
        }

        public static AnimalHabitat GetHabitat(string animalName)
        {
            if (AquaticAnimals.Contains(animalName))
                return AnimalHabitat.Aquatic;

            if (AerialAnimals.Contains(animalName))
                return AnimalHabitat.Aerial;

            return AnimalHabitat.Terrestrial;
        }
    }
}
