Planet artwork and optional UV maps

The supplied transparent PNG sphere illustrations are used for object-library and inspector thumbnails only. They are pre-lit, camera-projected images, not equirectangular maps. Projecting them onto live spheres would bake the old lighting into the surface, distort the far hemisphere, and flatten the dynamic lighting.

Live bodies use the procedural spherical surface renderer with multi-star lighting, eclipse visibility, atmosphere scattering, cloud movement, ring shadows and axial spin.

Optional real equirectangular maps can be added here using these exact suffixes: <body>_albedo, <body>_clouds, and <body>_night. The runtime loads them through Resources.Load. Albedo maps should be equirectangular with north at the top; cloud maps should contain a grayscale cloud mask; night maps should contain city-light emission. Supported body keys include sun, mercury, venus, earth, moon, mars, jupiter, saturn, uranus, neptune and the dwarf-planet keys.

Solar System Scope provides equirectangular planetary maps under CC BY 4.0: https://www.solarsystemscope.com/textures/ . Include attribution when distributing any of those maps.
