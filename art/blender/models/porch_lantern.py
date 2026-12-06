"""The porch lantern beside every front door. It is lit while its owner is
online, and matters most at night.

One object, Lantern. Its origin is where it meets the wall: the centre of
the back plate's back face. The lantern sticks out along -Y, so in Unity
its forward (+Z) points away from the wall. The glass uses the glowing
glass_warm swatch; the client turns the glow on and off.

Chunky and a little oversized, with fat rounded posts, a deep roof and
brass trim, so it reads from the overhead camera.
"""

NAME = "PorchLantern"
OWNER = "script"

LANTERN_Y = -0.22      # lantern centre, out from the wall
GLASS = 0.17           # glass width and depth
GLASS_HEIGHT = 0.19
GLASS_BOTTOM = -0.13


def build(kit):
    lantern = kit.Builder("Lantern")
    # Plate on the wall, and the arm out to the lantern.
    lantern.add(kit.box((0.15, 0.04, 0.26), "iron", round=0.018), location=(0, -0.02, -0.13))
    lantern.add(kit.cylinder(0.04, 0.03, "brass", sides=10, round=0.01),
                location=(0, -0.04, 0.03), rotation=(90, 0, 0))
    lantern.add(kit.box((0.055, 0.2, 0.055), "iron", round=0.02), location=(0, -0.12, 0.08))

    # The lantern: a base with a brass band, glass with corner posts, and a roof with a knob.
    y = LANTERN_Y
    lantern.add(kit.box((GLASS + 0.07, GLASS + 0.07, 0.045), "iron", round=0.02),
                location=(0, y, GLASS_BOTTOM - 0.06))
    lantern.add(kit.box((GLASS + 0.04, GLASS + 0.04, 0.02), "brass", round=0.008),
                location=(0, y, GLASS_BOTTOM - 0.016))
    lantern.add(kit.box((GLASS, GLASS, GLASS_HEIGHT), "glass_warm", round=0.015),
                location=(0, y, GLASS_BOTTOM), shade=False)
    half = GLASS / 2
    for sx in (-1, 1):
        for sy in (-1, 1):
            lantern.add(kit.cylinder(0.02, GLASS_HEIGHT, "iron", sides=8, round=0.006),
                        location=(sx * half, y + sy * half, GLASS_BOTTOM))
    roof_bottom = GLASS_BOTTOM + GLASS_HEIGHT
    lantern.add(kit.box((GLASS + 0.06, GLASS + 0.06, 0.03), "iron", round=0.012),
                location=(0, y, roof_bottom))
    lantern.add(kit.cone(0.18, 0.04, 0.1, "iron", sides=4, round=0.02),
                location=(0, y, roof_bottom + 0.03), rotation=(0, 0, 45))
    lantern.add(kit.ellipsoid((0.035, 0.035, 0.035), "brass", rings=6, sides=10),
                location=(0, y, roof_bottom + 0.15))
    lantern.build()
