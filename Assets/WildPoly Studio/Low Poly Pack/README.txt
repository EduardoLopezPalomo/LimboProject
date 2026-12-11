# WildPoly Studio - Animated Animals – Low Poly Pack

Documentation for WildPoly Studio Animated Animals (Low Poly).

Low-poly animated animals for Unity with prefabs, animator controllers, a demo scene, runtime UI scripts, and vertex-color materials.

## Documentation

This package contains low-poly animated animals, demo content, and a Render Pipeline Converter that preserves vertex colors for Built-in, URP, and HDRP.

## Quick Start

1. Import the package into your Unity project.
2. If using URP or HDRP, allow the converter prompt, or open Tools > WildPoly Studio > Render Pipeline Converter.
3. Open DEMO Scene.unity to preview the animals.
4. Drag prefabs from Prefabs/Animals/ into your scenes.

## Render Pipeline Notes

Animals use vertex color shaders (WildPoly Studio/VertexColor).
Do not convert them to Universal Render Pipeline/Lit or HDRP/Lit.

Built-in and URP share WildPoly Studio/VertexColor.
HDRP uses WildPoly Studio/VertexColorHDRP via the converter.

## Support

Publisher: WildPoly Studio
Contact through the Unity Asset Store listing.
