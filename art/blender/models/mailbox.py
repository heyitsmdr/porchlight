"""The mailbox in front of every house: a round-topped box on a wooden
post, with a door that drops open and a red flag that goes up while there
is unread mail.

Objects:
- Body: post, box and the flag's bolt, one mesh. Origin at the foot of the post.
- Door: the door and its latch. Origin on the hinge along the door's
  bottom edge. Rest pose is closed. Open is +95 degrees about X in Blender
  (the top swings out and down), which is localRotation = Euler(95, 0, 0)
  in Unity.
- Flag: origin on its pivot. Rest pose is down (arm along the box, pointing
  toward the door). Raised is -90 degrees about X in Blender, which is
  localRotation = Euler(-90, 0, 0) in Unity.
"""

import math

NAME = "Mailbox"
OWNER = "script"   # this script is the source; art/source/Mailbox.blend is rebuilt from it

POST = 0.09                  # post width
BOX_BOTTOM = 0.895           # height of the box's floor
BOX_WIDTH = 0.24
BOX_SIDE = 0.15              # straight part of the side, below the round top
BOX_LENGTH = 0.48
BOX_FRONT = -0.30            # y of the door end; the door faces -Y, toward the street
DOOR_SCALE = 1.06            # the door is the box outline a little larger
DOOR_THICKNESS = 0.025
DOOR_FRONT = BOX_FRONT - 0.018
DOOR_BOTTOM = BOX_BOTTOM - 0.007
DOOR_HINGE = (0.0, DOOR_FRONT + DOOR_THICKNESS / 2, DOOR_BOTTOM)
DOOR_OPEN_DEGREES = 95
FLAG_PIVOT = (BOX_WIDTH / 2 + 0.012, BOX_FRONT + BOX_LENGTH - 0.10, BOX_BOTTOM + 0.10)
FLAG_UP_DEGREES = -90


def build(kit):
    body = kit.Builder("Body")
    body.add(kit.box((POST, POST, BOX_BOTTOM - 0.035), "wood_post", bevel=0.008))
    body.add(kit.box((0.13, 0.36, 0.035), "wood_post_dark", bevel=0.004),
             location=(0, BOX_FRONT + BOX_LENGTH / 2, BOX_BOTTOM - 0.035))
    # The box. Its front is painted dark: that is the inside, seen when the door is open.
    body.add(kit.prism(kit.arch_profile(BOX_WIDTH, BOX_SIDE), BOX_LENGTH, "mailbox_blue",
                       front_swatch="shadow_inside"),
             location=(0, BOX_FRONT, BOX_BOTTOM))
    # The bolt the flag turns on.
    px, py, pz = FLAG_PIVOT
    body.add(kit.box((0.012, 0.03, 0.03), "metal_dark"), location=(px - 0.012, py, pz - 0.015))
    body.build()

    door = kit.Builder("Door")
    door.add(kit.prism(kit.arch_profile(BOX_WIDTH, BOX_SIDE, scale=DOOR_SCALE), DOOR_THICKNESS, "mailbox_blue_dark"),
             location=(0, DOOR_FRONT, DOOR_BOTTOM))
    door_top = DOOR_BOTTOM + (BOX_SIDE + BOX_WIDTH / 2) * DOOR_SCALE
    door.add(kit.box((0.05, 0.025, 0.035), "brass", bevel=0.004),
             location=(0, DOOR_FRONT - 0.012, door_top - 0.055))
    door_obj = door.build(origin=DOOR_HINGE)

    flag = kit.Builder("Flag")
    arm_length = 0.22
    flag.add(kit.box((0.012, arm_length, 0.022), "flag_red"),
             location=(px, py + 0.02 - arm_length / 2, pz - 0.011))
    flag.add(kit.box((0.012, 0.09, 0.075), "flag_red"),
             location=(px, py + 0.02 - arm_length + 0.045, pz - 0.011))
    flag_obj = flag.build(origin=FLAG_PIVOT)

    def pose(flag_up, door_open):
        def apply():
            flag_obj.rotation_euler = (math.radians(FLAG_UP_DEGREES if flag_up else 0), 0, 0)
            door_obj.rotation_euler = (math.radians(DOOR_OPEN_DEGREES if door_open else 0), 0, 0)

            def undo():
                flag_obj.rotation_euler = (0, 0, 0)
                door_obj.rotation_euler = (0, 0, 0)
            return undo
        return apply

    return {"_flag_up": pose(True, False), "_open": pose(True, True)}
