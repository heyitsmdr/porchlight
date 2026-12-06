"""The mailbox in front of every house: a chunky, round-topped box on a
wooden post, with a door that drops open and a red flag that goes up while
there is unread mail.

Objects:
- Body: footing, post, shelf, box and the flag's bolt, one mesh. Origin at
  the foot of the post.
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

POST = 0.17                  # post width: chunky, so it reads from the overhead camera
BOX_BOTTOM = 0.86            # height of the box's floor; low and stubby
BOX_WIDTH = 0.42
BOX_SIDE = 0.17              # straight part of the side, below the round top
BOX_LENGTH = 0.6
BOX_FRONT = -0.36            # y of the door end; the door faces -Y, toward the street
SHELF = 0.06                 # thickness of the board the box sits on
DOOR_SCALE = 1.07            # the door is the box outline a little larger
DOOR_THICKNESS = 0.045
DOOR_FRONT = BOX_FRONT - 0.03
DOOR_BOTTOM = BOX_BOTTOM - 0.012
DOOR_HINGE = (0.0, DOOR_FRONT + DOOR_THICKNESS / 2, DOOR_BOTTOM)
DOOR_OPEN_DEGREES = 95
FLAG_PIVOT = (BOX_WIDTH / 2 + 0.02, BOX_FRONT + BOX_LENGTH - 0.14, BOX_BOTTOM + 0.14)
FLAG_UP_DEGREES = -90


def build(kit):
    body = kit.Builder("Body")
    body.add(kit.box((0.32, 0.32, 0.1), "wood_dark", round=0.04))                       # footing
    body.add(kit.box((POST, POST, BOX_BOTTOM - SHELF), "wood", round=0.045))
    body.add(kit.box((0.26, 0.26, 0.08), "wood_dark", round=0.03),                      # collar under the shelf
             location=(0, BOX_FRONT + BOX_LENGTH / 2, BOX_BOTTOM - SHELF - 0.07))
    body.add(kit.box((0.3, 0.5, SHELF), "wood_dark", round=0.025),
             location=(0, BOX_FRONT + BOX_LENGTH / 2, BOX_BOTTOM - SHELF))
    # The box. Its front is painted dark: that is the inside, seen when the door is open.
    body.add(kit.prism(kit.arch_profile(BOX_WIDTH, BOX_SIDE, segments=12), BOX_LENGTH, "mailbox",
                       front_swatch="shadow_inside", round=0.04, segments=3),
             location=(0, BOX_FRONT, BOX_BOTTOM))
    # A rounded band around the back of the box.
    body.add(kit.prism(kit.arch_profile(BOX_WIDTH, BOX_SIDE, segments=12, scale=1.06), 0.05,
                       "mailbox_dark", round=0.018),
             location=(0, BOX_FRONT + BOX_LENGTH - 0.09, BOX_BOTTOM - 0.01))
    # The bolt the flag turns on, pointing out of the box's side.
    px, py, pz = FLAG_PIVOT
    body.add(kit.cylinder(0.03, 0.035, "brass", sides=10, round=0.01),
             location=(px - 0.035, py, pz), rotation=(0, 90, 0))
    body.build()

    door = kit.Builder("Door")
    door.add(kit.prism(kit.arch_profile(BOX_WIDTH, BOX_SIDE, segments=12, scale=DOOR_SCALE), DOOR_THICKNESS,
                       "mailbox_dark", round=0.018),
             location=(0, DOOR_FRONT, DOOR_BOTTOM))
    door_top = DOOR_BOTTOM + (BOX_SIDE + BOX_WIDTH / 2) * DOOR_SCALE
    door.add(kit.box((0.1, 0.05, 0.065), "brass", round=0.022),
             location=(0, DOOR_FRONT - 0.018, door_top - 0.1))
    door_obj = door.build(origin=DOOR_HINGE)

    flag = kit.Builder("Flag")
    arm_length = 0.3
    arm_front = py + 0.03 - arm_length
    flag.add(kit.box((0.026, arm_length, 0.045), "flag_red", round=0.012),
             location=(px, py + 0.03 - arm_length / 2, pz - 0.022))
    flag.add(kit.box((0.026, 0.16, 0.13), "flag_red", round=0.02),
             location=(px, arm_front + 0.08, pz - 0.022))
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
