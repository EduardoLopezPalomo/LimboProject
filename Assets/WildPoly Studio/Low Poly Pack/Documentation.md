# WildPoly Studio - Animated Animals – Low Poly Pack

## Documentation

Documentation for WildPoly Studio low-poly animated animals for Unity.

This package contains low-poly animated animals with a demo scene, UI, runtime scripts, and vertex-color materials.

### Quick Start

1. Import the package into your Unity project.
2. If using URP or HDRP, allow the WildPoly Studio converter to assign the correct shaders, or run it from `Tools → WildPoly Studio → Render Pipeline Converter`.
3. Open `DEMO Scene.unity` to preview all animals.
4. Drag animal prefabs from `Prefabs/Animals/` into your scene.

### Folder Structure

| Folder | Contents |
|--------|----------|
| `Scripts/` | Runtime C# scripts (`WildPoly.AnimatedAnimals` namespace) |
| `Editor/` | Render Pipeline Converter |
| `Prefabs/` | Animal prefabs and UI prefabs |
| `Meshes/` | FBX models |
| `Controllers/` | Animator controllers |
| `Creatures/` | ScriptableObject creature definitions |
| `Shaders/` | Vertex color and water shaders / materials |
| `UI/` | Icons and UI assets |
| `DEMO Scene/` | Demo scene |

### Render Pipeline

WildPoly Studio animals use **vertex color** materials (not Standard/Lit texture workflows).

- **Built-in Render Pipeline**: Supported out of the box via `WildPoly Studio/VertexColor`.
- **Universal Render Pipeline (URP)**: Same material uses the URP pass inside `WildPoly Studio/VertexColor`.
- **High Definition Render Pipeline (HDRP)**: Assign `WildPoly Studio/VertexColorHDRP` with the converter.

Do not convert these materials to URP/HDRP Lit. That removes vertex color rendering.

Converter menu:

`Tools → WildPoly Studio → Render Pipeline Converter`

### Input

The demo supports both the legacy Input Manager and the new Input System (`activeInputHandler: Both`).

### Support

Publisher: **WildPoly Studio**

For questions or support, contact the publisher through the Unity Asset Store.
