"""A street lamp: a stone footing, an iron post and a glass lantern under a
pointed cap. Lit from dusk to dawn.

One object, Lamp. Origin at the foot of the post. It looks the same from
every side. The glass uses the glowing glass_warm swatch; the client turns
the glow on and off. The light itself sits at LIGHT_HEIGHT.
"""

NAME = "StreetLamp"
OWNER = "script"

POST_TOP = 2.7
LIGHT_HEIGHT = 2.9      # centre of the glass, where the client puts the light


def build(kit):
    lamp = kit.Builder("Lamp")
    lamp.add(kit.cylinder(0.24, 0.1, "stone", sides=10, round=0.03))
    lamp.add(kit.cylinder(0.15, 0.3, "iron", sides=10, round=0.04), location=(0, 0, 0.1))
    lamp.add(kit.cylinder(0.06, POST_TOP - 0.4, "iron", sides=8), location=(0, 0, 0.4))
    lamp.add(kit.cylinder(0.085, 0.07, "iron", sides=8, round=0.02), location=(0, 0, 1.2))
    lamp.add(kit.cylinder(0.09, 0.08, "iron", sides=8, round=0.02), location=(0, 0, POST_TOP - 0.08))

    # The lantern head.
    lamp.add(kit.cylinder(0.15, 0.06, "iron", sides=8, round=0.02), location=(0, 0, POST_TOP))
    glass_bottom = POST_TOP + 0.06
    glass_height = 0.34
    lamp.add(kit.cylinder(0.13, glass_height, "glass_warm", sides=8, round=0.01), location=(0, 0, glass_bottom))
    for k in range(4):
        import math
        a = math.radians(45 + 90 * k)
        lamp.add(kit.box((0.03, 0.03, glass_height), "iron", round=0.008),
                 location=(0.13 * math.cos(a), 0.13 * math.sin(a), glass_bottom))
    cap_bottom = glass_bottom + glass_height
    lamp.add(kit.cone(0.24, 0.04, 0.2, "iron", sides=8, round=0.02), location=(0, 0, cap_bottom))
    lamp.add(kit.sphere(0.045, "iron", rings=4, sides=8), location=(0, 0, cap_bottom + 0.24))
    lamp.build()
