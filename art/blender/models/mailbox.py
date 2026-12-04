"""The mailbox in front of every house: a round-topped box on a wooden
post, with a red flag that the client raises while there is unread mail.

Objects:
- Body: post, box, door and latch, one mesh. Origin at the foot of the post.
- Flag: origin on its pivot. Rest pose is down (arm along the box, pointing
  toward the door). Raised is -90 degrees about X in Blender, which is
  localRotation = Euler(-90, 0, 0) in Unity.
"""

NAME = "Mailbox"
OWNER = "script"   # this script is the source; art/source/Mailbox.blend is rebuilt from it

POST = 0.09                  # post width
BOX_BOTTOM = 0.895           # height of the box's floor
BOX_WIDTH = 0.24
BOX_SIDE = 0.15              # straight part of the side, below the round top
BOX_LENGTH = 0.48
BOX_FRONT = -0.30            # y of the door end; the door faces -Y, toward the street
FLAG_PIVOT = (BOX_WIDTH / 2 + 0.012, BOX_FRONT + BOX_LENGTH - 0.10, BOX_BOTTOM + 0.10)


def build(kit):
    body = kit.Builder("Body")
    body.add(kit.box((POST, POST, BOX_BOTTOM - 0.035), "wood_post", bevel=0.008))
    body.add(kit.box((0.13, 0.36, 0.035), "wood_post_dark", bevel=0.004),
             location=(0, BOX_FRONT + BOX_LENGTH / 2, BOX_BOTTOM - 0.035))

    body.add(kit.prism(kit.arch_profile(BOX_WIDTH, BOX_SIDE), BOX_LENGTH, "mailbox_blue"),
             location=(0, BOX_FRONT, BOX_BOTTOM))
    # The door: the same outline a little larger, standing proud of the front.
    door_scale = 1.06
    body.add(kit.prism(kit.arch_profile(BOX_WIDTH, BOX_SIDE, scale=door_scale), 0.025, "mailbox_blue_dark"),
             location=(0, BOX_FRONT - 0.018, BOX_BOTTOM - 0.007))
    door_top = BOX_BOTTOM - 0.007 + (BOX_SIDE + BOX_WIDTH / 2) * door_scale
    body.add(kit.box((0.05, 0.025, 0.035), "brass", bevel=0.004),
             location=(0, BOX_FRONT - 0.03, door_top - 0.055))
    # The bolt the flag turns on.
    px, py, pz = FLAG_PIVOT
    body.add(kit.box((0.012, 0.03, 0.03), "metal_dark"), location=(px - 0.012, py, pz - 0.015))
    body.build()

    flag = kit.Builder("Flag")
    arm_length = 0.22
    flag.add(kit.box((0.012, arm_length, 0.022), "flag_red"),
             location=(px, py + 0.02 - arm_length / 2, pz - 0.011))
    flag.add(kit.box((0.012, 0.09, 0.075), "flag_red"),
             location=(px, py + 0.02 - arm_length + 0.045, pz - 0.011))
    flag_obj = flag.build(origin=FLAG_PIVOT)

    def raise_flag():
        import math
        flag_obj.rotation_euler = (math.radians(-90), 0, 0)
        return lambda: setattr(flag_obj, "rotation_euler", (0, 0, 0))

    return {"_flag_up": raise_flag}
