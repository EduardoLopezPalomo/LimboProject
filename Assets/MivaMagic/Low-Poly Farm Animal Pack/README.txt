LOW-POLY FARM ANIMAL PACK
========================

Five textured, rigged farm animals for the Universal Render Pipeline (URP):
Chicken, Cow, Horse, Pig and Sheep. Each animal includes a ready-to-use prefab,
Idle and Walk_InPlace animations, and an Animator Controller.

GETTING STARTED
--------------
Open Scene/SampleScene.unity to view the complete pack, or drag a prefab from
Prefabs/ into your URP scene. Press Play to play the default Idle animation.

Set the Animator boolean parameter IsWalking to true to play Walk_InPlace.
Set it to false to return to Idle. Transitions blend over 0.15 seconds.
Walking is in place; move the animal using your own movement system.
Apply Root Motion is disabled on the supplied prefabs.

MODELS
------
Animal      Height       Unity vertices     Triangles
Chicken     0.500 m           3,682             1,344
Cow         1.100 m           7,061             3,514
Horse       1.377 m           2,929             1,364
Pig         0.700 m           3,225             1,220
Sheep       0.767 m           6,998             2,566

5 models, 5 skinned meshes and 5 prefabs; 10,008 triangles in total.
Scale: 1 Unity unit = 1 meter. Forward: +Z. Up: +Y.
No LODs, colliders or gameplay scripts are included.

RIGGING AND ANIMATION
---------------------
Each animal uses a Generic Avatar. Clips are intended for the corresponding
animal; Humanoid retargeting is not supported.

10 looping clips, embedded in Models/*.fbx, at 24 frames per second:

Animal      Idle             Walk_InPlace
Chicken     4.000 seconds    1.000 second
Cow         4.000 seconds    1.500 seconds
Horse       4.000 seconds    1.500 seconds
Pig         4.000 seconds    1.333 seconds
Sheep       4.000 seconds    1.500 seconds

MATERIALS AND TEXTURES
----------------------
7 animal materials and 1 demo ground material use URP/Lit.
Cow and Sheep have separate eye materials.

15 PNG textures, all 2048 x 2048:
- Chicken: BaseColor, Roughness, MetallicSmoothness.
- Cow: BaseColor; roughness is set in the materials.
- Horse: BaseColor, Normal, Roughness, Metallic, MetallicSmoothness.
- Pig: BaseColor, Roughness, MetallicSmoothness.
- Sheep: BaseColor, Roughness, MetallicSmoothness.

Base Color uses sRGB. Normal, Roughness, Metallic and MetallicSmoothness maps
use linear data. Mipmaps are enabled.
Packed MetallicSmoothness stores metallic in RGB and smoothness in alpha.
Separate Roughness and Metallic maps are included for reuse.

COMPATIBILITY
-------------
Unity 6000.5.6f1 with Universal RP 17.5.0.
An active URP pipeline is required. Built-in and HDRP materials are not included.
No other asset packs or third-party runtime scripts are required.

CONTENTS
--------
Models/       FBX models, Generic Avatars and animation clips
Prefabs/      Animals with materials and Animator Controllers
Animations/   Animator Controllers
Materials/    URP Lit materials
Textures/     Texture sets organized by animal
Scene/        SampleScene.unity with all five animals
