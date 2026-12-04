"""The porch lantern beside every front door. It is lit while its owner is
online, and matters most at night.

One object, Lantern. Its origin is where it meets the wall: the centre of
the back plate's back face. The lantern sticks out along -Y, so in Unity
its forward (+Z) points away from the wall. The glass uses the glowing
glass_warm swatch; the client turns the glow on and off.
"""

NAME = "PorchLantern"
OWNER = "script"

LANTERN_Y = -0.2       # lantern centre, out from the wall
GLASS = 0.14           # glass width and depth
GLASS_HEIGHT = 0.17
GLASS_BOTTOM = -0.12


def build(kit):
    lantern = kit.Builder("Lantern")
    # Plate on the wall, and the arm out to the lantern.
    lantern.add(kit.box((0.12, 0.03, 0.22), "iron", round=0.012), location=(0, -0.015, -0.11))
    lantern.add(kit.box((0.045, 0.2, 0.045), "iron", round=0.012), location=(0, -0.11, 0.075))

    # The lantern: a base, glass with corner posts, and a roof with a knob on top.
    y = LANTERN_Y
    lantern.add(kit.box((GLASS + 0.05, GLASS + 0.05, 0.035), "iron", round=0.012),
                location=(0, y, GLASS_BOTTOM - 0.035))
    lantern.add(kit.box((GLASS, GLASS, GLASS_HEIGHT), "glass_warm", round=0.01),
                location=(0, y, GLASS_BOTTOM))
    half = GLASS / 2
    for sx in (-1, 1):
        for sy in (-1, 1):
            lantern.add(kit.box((0.026, 0.026, GLASS_HEIGHT), "iron", round=0.008),
                        location=(sx * half, y + sy * half, GLASS_BOTTOM))
    roof_bottom = GLASS_BOTTOM + GLASS_HEIGHT
    lantern.add(kit.cone(0.14, 0.035, 0.08, "iron", sides=4, round=0.01),
                location=(0, y, roof_bottom), rotation=(0, 0, 45))
    lantern.add(kit.sphere(0.028, "iron", rings=4, sides=8), location=(0, y, roof_bottom + 0.1))
    lantern.build()
