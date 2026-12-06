"""A street lamp: a stone footing, a chunky iron post with brass bands and
a big glass lantern under a rounded cap. Lit from dusk to dawn.

One object, Lamp. Origin at the foot of the post. It looks the same from
every side. The glass uses the glowing glass_warm swatch; the client turns
the glow on and off. The light itself sits at LIGHT_HEIGHT, the centre of
the glass (LampProp.lightPosition in the client).
"""

import math

NAME = "StreetLamp"
OWNER = "script"

POST_TOP = 2.66
GLASS_BOTTOM = POST_TOP + 0.06
GLASS_HEIGHT = 0.36
LIGHT_HEIGHT = GLASS_BOTTOM + GLASS_HEIGHT / 2    # 2.9 m


def build(kit):
    lamp = kit.Builder("Lamp")
    lamp.add(kit.cylinder(0.3, 0.12, "stone", sides=12, round=0.04))
    lamp.add(kit.cylinder(0.19, 0.36, "iron", sides=12, round=0.06), location=(0, 0, 0.12))
    lamp.add(kit.cylinder(0.08, POST_TOP - 0.48, "iron", sides=10, round=0.01), location=(0, 0, 0.48))
    lamp.add(kit.cylinder(0.115, 0.08, "brass", sides=12, round=0.03), location=(0, 0, 1.2))
    lamp.add(kit.cylinder(0.12, 0.1, "iron", sides=12, round=0.03), location=(0, 0, POST_TOP - 0.1))

    # The lantern head.
    lamp.add(kit.cylinder(0.2, 0.07, "iron", sides=12, round=0.03), location=(0, 0, POST_TOP - 0.01))
    lamp.add(kit.cylinder(0.17, GLASS_HEIGHT, "glass_warm", sides=12, round=0.015),
             location=(0, 0, GLASS_BOTTOM), shade=False)
    for k in range(4):
        a = math.radians(45 + 90 * k)
        lamp.add(kit.cylinder(0.022, GLASS_HEIGHT, "iron", sides=8, round=0.006),
                 location=(0.17 * math.cos(a), 0.17 * math.sin(a), GLASS_BOTTOM))
    cap_bottom = GLASS_BOTTOM + GLASS_HEIGHT
    lamp.add(kit.cylinder(0.24, 0.05, "iron", sides=12, round=0.02), location=(0, 0, cap_bottom))
    lamp.add(kit.cone(0.27, 0.05, 0.2, "iron", sides=12, round=0.04), location=(0, 0, cap_bottom + 0.04))
    lamp.add(kit.ellipsoid((0.055, 0.055, 0.055), "brass", rings=6, sides=10),
             location=(0, 0, cap_bottom + 0.29))
    lamp.build()
