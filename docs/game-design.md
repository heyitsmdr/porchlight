# Porchlight — Design Document

Last updated: 2026-12-09

> This file is the source of truth for Porchlight's design. An earlier online draft exists but is no longer maintained.

## Vision and pillars

Porchlight is an online life game built in Unity for PC and played from an overhead camera, where potentially thousands of players live in neighborhoods of up to 50 households. It is cozy and easy to play on the surface, with deep, intertwined systems underneath that players learn as topics get more advanced.

Items marked **Proposed** throughout this doc came up in discussion but are not yet confirmed.

- **Cozy surface, deep systems.** Gardening, mail and trading are easy to pick up. Power, water, production and politics open up as players get curious.
- **Active or passive.** Fully playable from an overhead camera, and glanceable on a second monitor. Nothing punishes a player for stepping away.
- **Neighborhoods are home.** Up to 50 plots, so active neighbors get to know each other well.
- **NPC floor, player ceiling.** NPCs keep every system running at a basic level. Players make it better, cheaper or bigger.
- **Systems feed each other.** Farming, engineering, crafting, jobs and governance are intertwined rather than separate minigames.

**Proposed: the porch light as a mechanic**

- A player's porch light turns on when they're online, so neighbors can see who's home. Players can also switch it on to say "come say hi."
- Every porch light in the neighborhood comes on at dusk, the same moment demand on the grid peaks.
- The title screen shows a quiet street at dusk with porch lights coming on one by one.
- The prototype already has the first part: a house's porch light is on while its owner is online.

## World structure

The world nests neighborhoods inside zones inside regions. Players reach other zones by train and other regions by plane.

```mermaid
flowchart TB
  subgraph Region["Region: reached by plane, governed by an elected party that decides by vote"]
    subgraph Zone["Zone: reached by train, governed by an elected official who founds new neighborhoods"]
      N1["<b>Neighborhood</b><br/>Up to 50 plots, starting around 30<br/>Governed by an elected mayor<br/>Town center, train station, airport<br/>Quarry, forest and other sites<br/>Named streets and house numbers"]
      N2["<b>More neighborhoods</b><br/>Each up to 50 plots"]
    end
    Z2["<b>More zones</b><br/>Each reached by train"]
  end
```

Each level has its own way in and its own elected government, from a mayor up to a ruling party.

**Decided**

- Each player is assigned a neighborhood, or can request one, for example to live near a friend. Moving between neighborhoods comes later.
- Each kind of neighborhood is a hand-made map, laid out ahead of time with its streets, scenery and plots. Many neighborhoods can share a map: each is its own copy with its own residents.
- A new player picks the kind of neighborhood they want, and the game finds a neighborhood of that kind with an empty plot.
- Every plot on a map has a fixed address: a house number and a street. The map numbers its streets; the street names belong to each neighborhood, so they can differ between copies and be renamed.
- When the map loads, the game asks who lives at each address and fills in their house, garden and other things that change. A plot can be moved on the map without changing its address, as long as it keeps enough room for what is built on it.
- The prototype map, Elm Street, is the first map. It has four streets and 28 plots: Elm Street (8 plots), with Oak Street (8) to the north and Birch Lane (8) to the south running alongside it, and Maple Avenue (4) joining their west ends. The post office stands on Maple Avenue at the head of Elm Street, facing down it. The produce stand stays at the east end of Elm Street. Trees, more street lamps, hedges and benches dress the streets. The grass is mottled, with drier and lusher patches, and tufts of long grass, wildflowers, shrubs and stones are scattered over the open ground; they are scenery, and characters walk through them. A street sign on a corner post names both streets where Maple Avenue meets Elm Street, Oak Street and Birch Lane: cream blades with green lettering.
- New players start on an empty plot with a small house.
- Players can move up to bigger houses later, so the house on a plot can change size. Every plot must have room for the biggest house it allows.
- Houses come in size classes, such as S, M, L and XL, where XL is a mansion. Each plot allows houses up to a size class, and the plot's info says so ("Supports houses up to XL"). A player who can afford a mansion needs a plot that allows one, so a bigger house can mean moving to a bigger plot.
- The prototype's size classes and footprints (width by depth): S 4 × 3 m, M 6 × 4 m, L 8 × 5 m, XL 12 × 7 m. Every plot on the Elm Street map allows houses up to M, and every house starts at S. The cap isn't shown in the world for now. Buying a bigger house isn't in the game yet.
- The whole plot is a grid of 1 m cells, from the front yard to the back. Players place things on their own plot by the grid: beside the house, in front, behind it. Garden boxes are the first thing placed this way (see *Gardening*). How bigger things such as buildings are placed (blueprints or something else) isn't settled.
- The house takes only the cells of its current size, so the space beside a small house is free to use. Growing the house needs the cells it will cover cleared first. The plot still keeps room for the biggest house it allows.
- Soil comes only in garden boxes, placed one cell at a time, so players can garden wherever they want on their plot. Tilling bare ground is gone.
- New plots start bare, with no garden box. New players place their own from the 4 garden boxes in their starting kit. A map can still give its plots a starting bed, but Elm Street doesn't. Vacant plots always match the map, so the old 8 × 6 starting beds were cleared from plots nobody lives on; plots people live on keep their boxes.
- The front walk from the street to the door stays clear.
- Houses, mailboxes, street lamps, trees, benches, hedges, town buildings and the produce stand are solid: characters can't walk through them. Walking into one slides you along it. The server enforces this, so neighbours can't pass through things either.
- Your front door opens only for you, when you walk up to your own house. Neighbours walking up to it don't open it, and other houses' doors stay shut for you. Later, houses you have been given permission to enter will open for you too (a permissions system, not built yet).
- You go into your house by walking into its front door. Inside, your character disappears and the camera turns to the house. Your house is the only one you can enter for now; houses you have permission to enter come later, the same way.
- While a player is inside a house and online, smoke rises from its chimney, and the whole street sees it, so neighbours know someone is home.
- Being inside is saved. Sign out inside and you sign back in inside. While you are signed out your porch light is off and your chimney doesn't smoke.
- Going in opens the House window. Its X closes it, and a house button on the rail, shown only while you are inside, opens it again. It shows a model of your house, a way to change your character's look (a placeholder for now) and your house storage. More will be added to it.
- Town buildings are a second kind of building, placed by the map and run by the town, not owned by a player. The post office is the first. Anyone can go in: its door opens for whoever stands in front of it, and you walk in through it the same way as into your house. Inside, your character disappears and the camera turns to the building, and being inside is saved, as with a house. Town buildings don't smoke.
- Exit house in the House window walks you back out. So does holding W, A, S or D: your character appears at the door and walks off in that direction. The key you walked in with has to be let go first, so holding it doesn't take you straight back out, so going in and out feels like one smooth movement.
- A neighborhood holds up to 50 plots. It starts partly built, around 30 plots, and the mayor's expansion contracts grow it toward the cap.
- Once neighborhoods are full, the zone official founds a new one.
- Every neighborhood has a town center, train station, airport and resource sites such as a quarry and a forest, all overseen by a mayor.
- There are many neighborhood variations.
- Streets have names and houses have numbers, so every player has a proper address.

**Proposed**

- Different neighborhood layouts have different resource sites, giving each variation an economic identity.
- Postal codes encode zone and region, and mail delivery time is worked out from the address.
- The mayor names new streets, or residents vote on the name.
- The post office forwards mail for a while after a player moves.
- NPC townsfolk fill the town center, shops and station so the neighborhood never feels empty.
- Streets have odd house numbers on one side and even numbers on the other, with houses facing each other in pairs. Each lot has a front yard, the house, then space behind it. Elm Street, Oak Street and Birch Lane work this way; Maple Avenue has houses on one side only.
- Only a plot's owner can plant and harvest on it for now. Neighbors help through gigs later.
- Plots that expansion hasn't opened yet show as empty lots.

On the technical side, one neighborhood of 50 players fits easily on one server instance, so a few thousand players means roughly a hundred neighborhoods.

## Gardening

Crops grow in garden boxes: raised wooden beds of soil that players place on their own plot. Boxes are the first thing players place by the grid.

**Decided**

- A garden box takes one 1 m cell: a square of soil boxed in by wood on all four sides, standing about 25 cm high, with the soil a little below the top.
- Boxes side by side join into one bed. Cells that share a side merge (not cells that only touch at a corner), and the wood runs around the outside of the whole soil area, in any shape: a row, an L, a ring.
- A garden box is also an item, called "Garden box", carried in the backpack until it is placed. It weighs 2 lb and costs 15 coins at the produce stand. New players start with 4, and since new plots start bare, these are their first garden.
- Right-clicking a garden box in the backpack offers Place. A see-through box then follows the pointer, snapped to the grid: green where it can go, red over the house, the front walk or another box. Left-click places one from the backpack. Placing carries on while there are boxes left; Esc or right-click stops.
- Dragging a garden box out of the inventory window starts placing straight away, with the see-through box on the pointer. Letting go on your plot places it, and placing carries on as above. Letting go back over a window stops.
- Garden boxes are placed from the backpack only, like seeds.
- Right-clicking a box on your own plot offers Pick up. It takes that one cell of the box, puts it back in the backpack as a garden box item, and the wood of the rest redraws around what is left.
- A cell can't be picked up while anything is planted in it, ripe or not, until it is harvested. A full backpack also stops it.

## Play modes

The game is played actively from an overhead camera, or passively on a second monitor beside a PC. The world runs in real time, so gardens grow, mail travels and utilities run while a player is away.

**Decided**

- Active play uses an overhead camera. Players move with WASD, and hold Shift to run.
- Walking is 4 m/s and running 7 m/s. Running costs nothing for now.
- Right-clicking something opens a context menu, and double-clicking interacts with it.
- Double-click is the default way to interact with anything in the world. The context menu holds the other options.
- Things you can interact with show a subtle hover effect, so you can tell them apart from scenery. The prototype brightens the object and makes it swell gently.
- Holding right-click controls the camera.
- Entering the world, the camera starts behind your character, looking the way it faces, fairly low (40 degrees down) and close (9 m). Scrolling and right-dragging change it from there.
- Passive play happens on a second monitor next to a PC, for now.
- Glance mode is a small resizable window that can stay on top of other windows.
- In glance mode the camera pulls back over the player's plot, with a feed of events such as mail arriving, crops ready or grid strain at dusk.
- Clicking into the glance window switches to full active play.

**Proposed**

- A quick right-click release without moving the mouse opens the context menu. Holding, or dragging more than a few pixels, moves the camera. Unity's Input System has Tap and Hold interactions for this.
- Single-click does something instant and harmless, like select or highlight, so it never waits to rule out a double-click.
- Glance mode is the same overhead camera, zoomed out.
- The feed also shows prompts like "shed running low, about 2 days left" and the weather forecast.
- Political votes stay open for about a day so members can vote from the glance window.

## Economy

Money comes in from wages, gigs, solar sales and crops, and drains out through rent, worker wages and supplies. Rent funds the town, and the town pays players through contracts.

```mermaid
flowchart LR
  Income["<b>Other income</b><br/>Official job wages<br/>Gigs and mundane jobs<br/>Solar sold to the grid<br/>Crop sales<br/>Trash cleanup"] --> Residents["<b>Residents</b>"]
  Residents -- "rent and taxes" --> Treasury["<b>Town treasury</b>"]
  Treasury -- "funds" --> Contracts["<b>Mayor's contracts</b><br/>Pipes, lines, new plots"]
  Contracts -- "wages for contract work" --> Residents
  Residents -- "spending" --> Sinks["<b>Money sinks</b><br/>Robots and upkeep<br/>Shed supplies<br/>Shop purchases"]
```

Rent and taxes go to the treasury, the treasury funds contracts, and contract wages return to residents.

**Decided**

- **Income:** job wages, paid gigs and mundane jobs, solar power sold back to the grid (varies with weather and sunlight), crop sales, and cleaning up trash around town.
- **Money sinks:** rent, garden robots and their upkeep, and supplies to stock the shed.
- **Rent** covers plot fees and taxes that fund utilities.
- Rent appears as an itemized bill: plot fee, town tax, and utilities based on actual usage. Rain barrels and solar lower the bill, which pulls casual players into engineering.
- Rent and taxes flow to the town, which pays for the mayor's contracts. Workers who complete contracts spend their pay at shops and trading posts.
- The currency is called **coins** for now. Amounts are whole coins.
- Every player has a wallet with a full journal. Each coin in or out is recorded with the time, the amount, the balance after, what it was for and who the other party was. Players can page back through their whole history.
- First money loop: new players start with 50 coins and a few seeds. Seeds cost coins, ripe tomatoes sell to an NPC produce stand, and a plot fee is charged on a timer. Rent goes to the town treasury.
- Prototype prices: a seed costs 2 coins, a ripe tomato sells for 5, and the plot fee is 20 coins per rent period. These hold until more of the game uses money, then pricing gets a full rethink.

**Proposed**

- Unpaid rent is recorded as owed and collected when the player next has the coins. For now it only sends a warning letter; eviction comes later.

**Eviction**

- A player who stops playing sees income dwindle. Bills go unpaid, and the player is eventually evicted.
- Eviction is gentle and predictable. Warnings arrive in the mailbox with plenty of lead time, and players can prepay rent before a vacation.
- Evicted players' belongings go to storage rather than being deleted. A returning player can request a new plot.
- Passive play should earn enough to cover rent, so eviction only reaches players who are truly gone.
- Freed plots keep neighborhoods lively and give newcomers a place to move in.

## Jobs and gigs

Jobs pay a wage, and a job board lists both official town positions and gigs posted by neighbors. Every official position has an NPC fallback, so no neighborhood breaks when a player quits.

**Decided**

- The job board focuses on the player's own neighborhood, but also lists openings in other neighborhoods a player could move to.
- Neighbors can advertise a position locally, zone-wide or region-wide.
- **Official positions** such as power operator, water operator and mayor pay a wage. Anyone can apply, but certified players do the job noticeably better and earn higher pay.
- If an official holder goes inactive or is evicted, the position reopens on the board automatically. A basic NPC utility keeps things running until someone takes it.
- **Neighbor gigs** are mundane jobs players post, often while idle: water my garden while I'm away, build a fence, deliver 20 tomatoes. They pay too.
- **Garden robots** tend a player's crops instead of hired NPC workers. See Garden robots below.
- Players can still hire a neighbor for garden work through a gig.
- Moving for a job makes neighborhoods compete for residents.

**Proposed**

- Only a handful of positions per neighborhood need a player: mayor, a couple of utility operators, maybe a site foreman. NPCs cover the rest.

## Garden robots

Little AI robots tend players' crops in place of hired NPC workers. Players program each robot with a set of rules, and the robot follows them to do its tasks.

**Decided**

- Robots replace hired NPC workers for tending crops and similar tasks.
- Players program robots in-game with a set of rules, and the robot follows those rules to perform its tasks.
- Robots keep working as long as the shed stays stocked.
- Players build rules from visual blocks first. Text scripting unlocks later as an advanced skill.

**Proposed**

- Blocks and scripts produce the same rules underneath, so a player can open a block program as script to see how it reads. That makes blocks a gentle on-ramp to scripting.
- Robot programs run on the server in a sandbox with a step budget per tick, so no program can stall a neighborhood.
- Rules read as "when this, do that", in priority order. For example: when soil is dry, water it; when a crop is ripe, harvest it into the shed; when seeds run low, mail me.
- A basic robot with a ready-made program is always for sale at the hardware store, as the NPC floor. Custom programs and better-built robots do more, as the player ceiling.
- Robots run on power and recharge from the grid or rooftop solar, adding load the utility operator plans for.
- Robots are crafted from production-chain parts such as wire and metal. Part quality affects how well they work, and slow decay means they need occasional repair.
- The programming skill is taught at school, and a programming certificate unlocks text scripting.
- Players can share or sell their programs at the trading post or by mail.
- Robots work only on their owner's plot, so they never replace gigs, jobs or trash pickup around town.
- The glance feed shows each robot's activity log, such as "watered 6 plants, skipped tomatoes: shed out of fertilizer".

## Trash and cleanliness

Trash slowly turns up around town, and anyone can pick it up for a little cash. How much trash is lying around also sets the neighborhood's cleanliness score.

**Decided**

- Trash appears randomly around town over long periods of time.
- Players can pick it up and throw it out at a nearby trash bin to earn a little extra cash.
- Trash feeds a neighborhood cleanliness score.

**Proposed**

- Sorting what you pick up into trash, recycling and compost pays more. Scrap metal, glass and food waste then feed the production chains and compost.
- Trash still appears at random, but more often near busy shops, after events and on windy days.
- A tidy neighborhood attracts new residents and keeps NPC townsfolk happy, which gives neighborhoods something to compete on.
- The mayor can hire a sanitation worker or post cleanup gigs to keep the score up.
- Payouts stay small and taper off for each player over a day, so trash pickup stays a pleasant side activity rather than a grind.
- Later, waste could become a third utility beside power and water: bins fill up, someone empties them, and the landfill or recycling center has limited capacity.

## Skills and education

Players get better at skills by doing tasks, or by attending classes while idle. Some skills also need a certificate that takes both practice and coursework.

**Decided**

- Doing a task improves its associated skill.
- Players can attend a school and sit in class to improve a skill without practicing it. This is a core form of idle play.
- Some skills require a degree or certificate, earned through both practice and classes.
- Anyone can apply for an official position, but certified players do the job noticeably better and earn higher pay.

**Proposed**

- Practice builds raw skill faster, while classes are slower but can be taken idle.
- Each town center has a community school for basics. Zones have trade schools and regions have universities for advanced certificates.
- NPC teachers always run basic classes. Skilled players with a teaching certificate can teach too, earning tuition while their students learn faster.
- Courses run as a set number of sessions with tuition paid up front, so idling can't soak up unlimited skill.
- A garden robot tends crops while the player is in class, so study time and income overlap.
- Some contracts require a license, such as stringing power lines.

## Engineering systems

Power and water are simulated networks that every house depends on. Most players only see their lights on and their garden watered, while the depth opens up for those who want it.

**Decided**

- Power and water buildings are overseen by players in utility jobs, with a basic NPC utility as the fallback.
- The mayor creates contracts for the power and water authorities to lay more lines and pipes.
- Rooftop solar sells extra power back to the grid. Output varies with weather and sunlight.

**Proposed**

- Depth comes in layers:
   1. Everyone: lights work, the garden is watered, and the bill shows usage.
   2. Hobbyists: rain barrels, wells and rooftop solar on their own plot.
   3. Utility operators: balancing supply and demand, line capacity, outages and storage.
   4. Mayor and higher: planning expansions and funding infrastructure.
- Everyone turns lights on at dusk just as solar drops off (the real-world "duck curve"). Operators decide on storage and the buy-back rate for solar.
- Water needs pressure, so elevation and water towers matter.
- Weather is simulated per zone or region, with a forecast in the glance feed.
- Regions have different climates. Sunny regions suit solar, rainy ones suit rain barrels.
- Industrial workshops are large loads the utility operator has to plan for.

## Crafting and production

Crafting and production are in the game as deep systems intertwined with power, water, trade and the town. Raw materials come from resource sites the town owns.

**Decided**

- Each neighborhood has resource sites such as a quarry and a forest.
- Production chains are deep and connect to the other systems.

**Proposed**

- **Regional materials.** Each region has different raw materials, such as copper and iron, timber, or clay and sand. No region can build everything alone, so trade between regions matters.
- **Example chains.** Copper ore to ingot to wire to power lines. Sand to glass to solar panels. Clay to water pipe.
- **NPC floor.** The hardware store always sells basic pipe, wire and poles at a premium. Players with workshops make them cheaper or better.
- **Grid-aware workshops.** A smelter draws heavy power, so crafters schedule production around cheap midday solar.
- **Quality matters.** Cheap pipe leaks and loses pressure, and better wire loses less power over long lines.
- **Closed loops.** Garden scraps become compost and fertilizer, timber becomes furniture, and cooked meals buff workers.
- **Cozy surface.** Basic crafting is a workbench with simple recipes for furniture and decorations.
- **Site management.** Anyone can gather slowly by hand, while jobs and player operations work at scale. Forests regrow slowly, quarries run out, and the mayor sets permits or quotas.
- **Prototype first.** Build one complete chain, such as clay to pipe to a water main the mayor contracted, before adding more.

## Item quality and decay

Everything players grow, gather or craft has a quality rating shaped by many factors. Higher quality sells for more and works better.

**Decided**

- Items from plants, crafting and other sources carry a quality rating based on many factors.
- Higher-quality items sell for more and are more useful in how they're used.
- Items decay very slowly over time.

**Proposed**

- Most players see quality as stars. Hovering shows the exact rating and the factors behind it.
- **Crop factors:** seed quality, soil and fertilizer, consistent watering, weather fit, who tended it, and harvest timing. Saving seeds from a great harvest improves the next one.
- **Crafting factors:** input quality carried through the chain, tools, the crafter's skill or club rank, and steady power during production.
- **Extraction factors:** how rich the site is. A fresh quarry seam yields better stone than one nearly worked out.
- Quality compounds across the town. Better pipe leaks less, water pressure holds, and crops come out better.
- In use, better pipe and wire lose less, better fertilizer gives bigger yields, and better meals give longer buffs.
- NPCs produce at a fixed middling quality, so skilled players are clearly better without NPC goods being useless.
- Items carry a maker's mark, such as "tomatoes grown at 14 Elm St", so players build reputations.
- Slow decay keeps steady demand for growers, crafters and certified repair work.

## Inventory

Everything a player owns sits somewhere specific, and managing it is a deep system in its own right, in the spirit of EVE Online. Where an item is decides what you can do with it.

**Decided**

- Inventory is a full system with deep management, not a simple bag.
- Every item stack has its own identity, an item type, a quantity and a location. Items are tracked individually by the server.
- Items live in containers. Each player has a backpack they carry and storage at their house.
- Containers have a capacity measured by weight, and each item type has a weight per unit. Every item needs a weight. Weight was chosen over volume because measuring solid goods like tomatoes in gallons or litres feels wrong.
- The first capacities: a backpack holds 30 lb, house storage 500 lb, and a tomato weighs 6 oz.
- Location matters. The backpack can be used anywhere, but house storage can only be used while standing at your own house. Selling and buying happen from the backpack at the shop.
- Players can move items between containers, split stacks, merge stacks and stack everything in a container.
- Harvested crops and purchases go into the backpack. Planting uses seeds from the backpack.
- Right-clicking a stack in the inventory opens a menu of what can be done with it, such as Place for a garden box.
- Every item's right-click menu ends with Details, in the inventory and on placed items in the world such as a garden box. It opens an item details window: a model of the item the player turns by holding left-click and dragging (scroll zooms, double-click resets), its description, and its properties. Properties so far: weight, whether it stacks, whether it can be placed, how many you have and where, and shop prices. New item properties are added as rows there.
- Item types have a description, and say whether they stack and whether they can be placed. Items that don't stack are always stacks of one and never merge. Every item so far stacks.

**Proposed**

- Crates and other containers that are themselves items, can be nested and can be moved or mailed.
- Stacks only merge when type and quality match, once quality ratings exist.
- Sheds, workshops and vehicles each have their own storage.
- Shared storage for families and clubs, with per-member permissions.
- Inventory search, filters and sorting by name, type, weight and value. Search and sorting by name, quantity and weight are in the first window.
- Bulky but light items (a mattress, a canoe) may need a second limit, such as volume or a size class, on top of weight.
- The inventory window lists only what you carry and the storage near you (house now, later sheds and other storage). Storage out of reach is not listed. Drag stacks between containers to move them, or onto a matching stack to merge.
- A separate screen or tab will let players look through and search all their containers, wherever they are.

## Mail, trading and markets

Every house has a mailbox that sends and receives items with anyone in the game. Markets have the same three scopes as the map: neighborhood, zone and region.

**Decided**

- NPC shops sell basic goods.
- Trading posts let players sell to their own neighborhood.
- Players can list items for sale to their zone or region. They put the items in their mailbox, where the items are collected and mailed to the buyer.
- First mail slice: every house has a mailbox. Players send a short letter, with items from their backpack attached, to another address on their street. Sending and taking attached items only work while standing at your own mailbox.
- Mail takes real time to arrive. Within the prototype street it is a flat delay.
- The town sends letters too. A rent warning arrives as a letter from the town hall instead of a passing notice.
- Players are told when mail arrives.
- The neighborhood has a post office, a town building anyone can walk into (see *World structure*). Going in opens the Post Office window: a model of the post office, and tabs for the mail queue and the counter. Both are placeholders for now; seeing the mail queue and other post office duties come later.
- Later, an NPC post office worker carries the mail. When mail is waiting, the worker walks to the sender's mailbox and picks it up. Mail for the same neighborhood goes straight to the recipient's mailbox. Mail for another zone or region goes to the neighborhood post office, which sends it on to the post office in the destination neighborhood, and from there it is delivered to the recipient's mailbox.
- Once the post office worker exists, delivery time comes from the worker's rounds and walking distance instead of a flat delay.
- Players can take the post office job, or gigs delivering mail, with the NPC worker as the floor when nobody does.
- Double-clicking your mailbox opens your mail. Right-clicking it offers Check Mail and Send Mail.
- The mailbox door opens while you are reading or writing mail within reach of your mailbox. It closes when you close the mail window or walk away. Walking away leaves the window open, but sending and taking items wait until you are back in reach.
- Neighbors see your mailbox as you do. The flag goes up on your house while you have unread mail, and the door is open while you are using your mail at the mailbox. The server decides both, so everyone on the street sees the same thing.
- Later, players can customize their mailbox, such as its colour and style. This is shelved as a future quality-of-life feature.

**Proposed**

- Only your own mailbox can be clicked for now. A neighbor's mailbox could later offer to write them a letter.
- Mail takes real time to arrive, scaled by distance: quick within a neighborhood, about an hour across a zone, longer across a region.
- Letters can be read from anywhere, including the glance window. Only sending and taking items need you at the mailbox. The prototype works this way.
- New residents get a welcome letter. The prototype sends one.
- A mailbox holds a limited number of letters. Sending to a full mailbox is refused, except for letters from the town.
- Attached items stay with the letter until the recipient takes them, and a letter can't be thrown away while it still holds items.
- Coins can be sent by mail, so neighbors can pay each other for trades.

## Governance

Each level of the map has its own elected government: a mayor for the neighborhood, an official for the zone, and a party for the region. At the region level no single person decides anything.

**Decided**

- The mayor oversees the neighborhood: plans expansions, adds plots, and creates contracts for the power and water authorities.
- Zones will eventually be led by an elected official, who founds new neighborhoods when existing ones are full.
- Regions are controlled by an elected party. Every decision or change is made by party vote.

**Proposed:** what each level controls, matching the tiers of a real power grid.

| Level | Controls | Grid tier |
| --- | --- | --- |
| Mayor (neighborhood) | Plots, street names, local power and water networks, resource site permits, local taxes | Distribution |
| Zone official | Train lines, connections between neighborhoods such as shared lines or a reservoir, founding neighborhoods | Transmission |
| Region party | Airports, power plants and dams, region-wide taxes, trade policy between regions | Generation and planning |

**Proposed guardrails**

- Tax caps.
- Term limits and regular elections.
- The NPC floor as a guaranteed right: no government can drop a neighborhood's water or power below the NPC baseline.
- Proposals stay open for voting for about a day, to suit async play.

## Social groups

Players can belong to three kinds of groups: families for close friends and family, clubs for specialization, and political parties.

**Decided**

- **Families** are small groupings of real friends or family.
- **Clubs** let players specialize in certain areas, which helps them with everyday tasks.
- **Political parties** are open to everyone. A mayor, a zone leader or an individual player can be a member. A party can eventually control a region.

**Proposed**

- Families share storage, can move together onto neighboring plots, and can cover each other's rent while someone is away.
- Clubs teach the game's depth. The gardening club teaches soil and yields, and the engineering club teaches load balancing and water pressure.
- Rising through a club's ranks unlocks recipes and perks.

## New player experience

**Proposed:** the first week introduces each core system once, in a gentle order.

1. **Arrive by train.** The first view of the new neighborhood is from the station platform.
2. **Get the keys.** An NPC greeter at town hall, or the mayor if online, walks the player to their address.
3. **Check the mailbox.** It holds a welcome letter, a packet of seeds and a starter tool.
4. **Plant something.** The first garden is watered from the tap, already drawing on the town's water system.
5. **Take a first gig.** A neighbor's posting earns the first money and an introduction.
6. **Get the first bill.** About a week in, the itemized rent bill arrives. By then the player has earned enough to pay it.

After that, clubs, workshops and politics are there whenever the player gets curious.

## Art direction

The game moves from placeholder shapes to real models over time. Models are built in Blender and kept in the repo, so they can be rebuilt when the style changes. How that works is in [architecture.md](architecture.md).

**Decided**

- Models are made in Blender. The scripts that build them and the `.blend` files both live in the repo, so changes to a model or to the art direction are tracked with the rest of the game.
- The mailbox is the first real model.
- Low-poly models with a warm palette and good lighting.
- Two Point Museum (Two Point Studios) is the direct inspiration for Porchlight's art direction. Porchlight aims for the same style: its colour schemes, shapes, lighting and overall look and feel. The style is the target; the models, characters and designs are Porchlight's own. HomeGrown (ThinMatrix) was the first reference and is replaced by Two Point Museum.
- What that means in practice: chunky, rounded, slightly caricatured shapes with clean silhouettes; bright, saturated but warm colour; simple, clean surfaces rather than realistic textures; soft lighting that spreads around the scene, with bright areas near light sources and darker corners; props and characters exaggerated so they read and look funny from the overhead camera.
- The game leans on light sources rather than bright, flat ambient light, especially at night.
- For now, in-game models keep being made with the Blender scripts, aiming at the Two Point Museum style, so development keeps moving. Outsourcing characters and hero props comes later (see Proposed).
- The game has a day and night cycle. At night the light comes from porch lights, windows, street lamps and other light sources, and night is where they matter most.
- The starting house is a real model, built in Blender like the others, about the size of the old placeholder house (the S footprint, 4 × 3 m). It has a triangle (gable) roof, a front door that opens when you walk up to it, a chimney that smokes while someone is inside and online, and the porch lantern, still lit while the owner is online.

**Proposed**

- Rounded, bevelled shapes with smooth shading instead of hard facets. Chunky proportions, with props and characters a little oversized so they read from the overhead camera. The first mailbox is faceted and slim, so it gets reworked once the style is set.
- Colour stays mostly flat, from one shared palette, so a palette change recolours every model that uses it. Lighting adds the depth: soft shadows, an ambient gradient from the sky, and gentle colour grading. Two Point Museum's surfaces have a little more to them than flat colour (soft gradients and simple painted detail), so this may need per-model textures.
- Later, a hybrid way of making models: scripts for modular kit pieces and simple props (house parts, fences, mailboxes), a freelance stylized 3D artist for characters and a few hero props that set the style, and AI 3D generators (such as Tripo) only for concepts and blockouts, not for shipped models.
- Commission 2D concept art or a short style sheet before building many more models, so there is a fixed target to match.
- Check the character proportions against Two Point Museum's, whose people are stubbier and more caricatured than the current test character.
- Light sources glow: windows, lamps and porch lights are emissive and bloom slightly, so even far away a lit street reads at a glance.
- Dusk is the signature moment. The sky warms, ambient light drops, and lights come on one by one, which also ties into the grid's evening peak.
- Characters follow the same soft, rounded style. Their proportions and customization are in *Characters and appearance*.
- Models read clearly from the overhead camera: strong silhouettes and clear colours over fine detail.
- Moving parts show state, like the mailbox flag swinging up for unread mail.
- Still to settle: the palette, scale and grid for modular pieces such as house parts, and polygon and texture budgets with 50 households in view.
- A first style pass toward Two Point Museum: a brighter, more saturated palette (teal mailbox, slate-blue iron instead of black, warm wood, bright brass), a soft gradient on every part so it is darker at its foot, and a chunkier mailbox, porch lantern and street lamp. Previews are in `art/previews/`.
- The prototype has a style test of all this: a reworked, chunkier mailbox, a porch lantern and street lamps, front windows that glow while someone lives there, and day, dusk and night looks (press T). Street lamps come on at dusk. It is a test to react to, not a final look.
- The first starting house model (`HouseSmall`, previews in `art/previews/HouseSmall*.png`): warm tan walls with cream trim, a slate-blue roof whose gable faces the street with a round attic window, a cherry-red door with a round window, front windows with flower boxes, a window on each side, and a brick chimney at the back of one slope. The door swings inward into a dark doorway, opens when you are near your own doorstep, and closes when you leave. All windows, the attic window and the door's window glow at night while someone lives there. A vacant house is shown slightly dimmed. Bigger size classes keep the placeholder boxes until they have models.
- Chimney smoke is soft grey puffs that rise, drift with a light breeze, swell and thin away. For now it means someone is home (inside and online). Later a fireplace, cooking or the heating part of power could make it smoke too.
- A placeholder logo: a lit porch lantern on a night sky, used as the app icon, with a wordmark and a banner of a street at dusk. The wordmark uses Georgia Bold until the game has its own font, ideally a rounded one that matches the models. The files are in `art/brand/`.

## Characters and appearance

Each player has one character, seen by the whole street. Players change how it looks by picking parts and colours. The first character model is a test to react to. It is in the game, but every player wears the same default look until appearances are saved on the server.

**Decided**

- Characters are stylized people about 1.6 m tall, with a big round head about a quarter of their height. This is taller and more human than a chibi toy, so clothes show, while the head still reads from the overhead camera.
- Faces have simple modelled features: small dark eyes with a highlight, a nose, a small mouth and eyebrows. Eye shape and brows are customization options.
- Characters are animated. The first animations are standing (a slow breath), walking and jumping. More come later for in-game actions, so animations are built to be added one at a time.
- The walk is brisk and bouncy, close to a jog, because short legs have to cover the walking speed of 4 m/s. Steps speed up and slow down with the character, so feet don't slide. Running uses the same walk, played faster.
- Space makes the character do a hop on the spot, arms swung forward and out (not overhead). One arm leads and the other trails a little lower, and the lead swaps from jump to jump, so it never looks mechanical. A jump lasts about three quarters of a second. Jumping on the move is a running leap instead: one knee drives forward and the push-off leg trails behind, so the legs don't snap straight mid-stride. Tapping Space again as it lands goes straight into the next hop. Neighbours see it too. A jump is only for show: it can't clear fences or reach anything.
- Players change their character's look from the House window, while inside their house. For now it shows the default look and a Customize button that isn't working yet.
- Every character has a name, shown to the whole street. Your own name is in the top left of the screen. Other players have their name floating over their head, and townsfolk and shops have theirs in a warm yellow so they can be told apart from players. Every house has a nameplate over its roof with its address, such as "1 Elm Street", and the owner's name once someone lives there: "1 Elm Street (Pixyl)". Town buildings have theirs in the same warm yellow. Names stay the same size at any zoom and fade out in the distance.
- Players signed in with Steam are named after their Steam display name, like other Steam games. It can only be changed in Steam. The game picks up a new Steam name the next time they sign in.
- The main menu has no name field. Above Enter it shows who you are signed in as: your Steam avatar and name, under "Signed in with Steam". Until the avatar arrives, or without Steam, the first letter of the name stands in for it.
- Without Steam (local development), the name comes from the command line, and the menu says "Development sign-in".
- The front door of every lived-in house has a brass plaque with the owner's name on it. A vacant house has none.

**Proposed**

- A character is built from parts, one per slot: face, brows, hair, top, bottom and shoes. Bald and no brows are options. Short sleeves, shorts and skirts show skin below them, so no part has to hide another.
- Six colours are each player's to pick: skin, hair (the brows match it), top, a top accent (the shirt under a cardigan), bottom and shoes. Skin comes from a range of preset tones; clothes and hair from wider palettes, including a few unnatural hair colours.
- The first set of parts: two faces (round eyes, tall oval eyes), two brows (soft, arched), five hair styles (short, bob, long, bun, curls), three tops (tee, sweater, cardigan), three bottoms (trousers, shorts, skirt) and two pairs of shoes (sneakers, boots). Previews are in `art/previews/Character*.png`.
- One body shape for everyone for now. Height and build options can come later.
- Hats, glasses and other accessories come later. Hats need hair styles that fit under them.
- Appearance is saved on the server and sent to everyone on the street, like a player's position. New players pick a look before they first step out of their house.
- Clothes could later be items: bought at a shop, crafted from cloth, or mailed as gifts, so the wardrobe ties into the economy.
- Houses need taller doors: the placeholder door is 1.6 m, the same height as a character. The starting house model's door is 1.98 m.
- Later animations follow what the player does: building a garden box, planting, watering, opening the mailbox, waving to a neighbour.

## User interface

The UI is a set of windows over the world, built from shared parts so each new system adds content rather than its own chrome. The style is "Toybox": bright, chunky and friendly, in the spirit of Two Point Museum, but still able to hold dense windows with filters and tables. The direction was picked from three mockups: [Porchlight UI style directions](https://claude.ai/artifact/WAbLvnLLdG8TAsmmHPMz8u) (C · Toybox). An earlier dark, EVE-inspired concept is replaced: [Porchlight UI concept](https://claude.ai/artifact/GU2qj2YjAUxQp821L9DAnL).

**Decided**

- The UI follows the Toybox direction: white panels with large rounded corners, a soft solid drop shadow under each panel, and dark plum text instead of black. It replaces the earlier dark, frosted EVE-style panels.
- Each system has its own bright colour, used for its window header, its rail button and its main buttons: inventory teal, mail coral, wallet yellow, character purple. Several open windows can be told apart at a glance.
- Buttons are chunky, with a darker bottom edge so they look pressable. Fields, chips and table rows are soft rounded shapes on a pale lavender tint rather than lines and borders.
- HUD pieces (address, clock, coins) are white pills, each with a round coloured icon.
- Rounded display type for titles and big figures, a rounded sans for body text, and tabular numerals so columns line up. The game uses Baloo 2 ExtraBold for titles, big figures and buttons, and Nunito for the rest. Both are free under the SIL Open Font License.
- The world stays the colourful part of the screen; the UI is white and bright, not dark.
- Windows have no collapse or minimize button. The header ends with a close button only.
- Right-click menus look the same everywhere, in the world and in windows: a small white panel with a solid bottom edge and a drop shadow, the thing's name as a header in its system colour, then its actions as buttons. It pops in like a window, and a click outside it or Esc closes it.
- Tab opens and closes the inventory, as well as I.

**Proposed**

- Mail and inventory are the first windows built on the shared window shell in the game.
- Apart from system colours, colours carry meaning only: green for gains, blue for water, red-orange for strain and overdue rent.
- Every window uses one shell: a coloured header with an icon tile, title, context and close; optional tabs or filter chips; a content area; an optional footer. Windows can be dragged, resized and snapped. Layouts are saved.
- A white rail attached to the left edge of the screen holds one round coloured button per window, with a hover label and hotkey for each, badges for unread items and a ring on open windows.
- Fixed HUD pieces: your name, then your address, top left; time, weather, solar, water, grid load and coins top right; a Nearby list and event feed on the right; the selected object bottom centre, with its actions as hotkeyed buttons; toasts bottom right.
- There is no controls reminder on screen. The prototype's bar of controls along the bottom was removed.
- Built so far in the game: the rail (inventory, wallet, mail, with an unread badge on mail), your name and address top left, the time and coins with the rent countdown top right (click the coins for the wallet), toasts for notices and errors, and a line while the server can't be reached. Solar, water and grid load join the top bar when those systems exist.
- Selected objects in the world get corner brackets and a label.
- Context menus mark the double-click action.
- Glance mode reuses the same parts at a smaller size: a header bar, a small view of the street, and the feed.
- The game opens on a main menu over a small porch at night (its own scene, so it can be edited in the Unity Editor), lit by one porch lantern, with moths around the lamp and fireflies in the yard. Every so often the lantern stutters for half a second, with a faint buzz and soft ticks. The sound is made in code until the game has recorded sound effects. A slow, instrumental lo-fi track plays quietly underneath (electric piano, muted guitar, upright bass, brushed drums, crickets), made with Suno. It fades in as the menu opens and out on Enter. The title, who you are signed in as and the buttons sit on the left: Enter, Settings (greyed out until there is a settings window) and Exit. Enter signs in first while the porch stays up, with a spinner on the button. If sign-in fails, the reason shows under the button and Enter becomes Try again. Once signed in, the camera moves to the front door and in through it in one smooth motion. The door creaks open (quietly, a sound made in code) onto the dark house as the camera comes up to it, and the screen fades as the camera goes through into the dark. The dark stays, with a small spinner if it takes a moment, until the neighborhood is ready. Players never see an empty world.
- The main menu porch can be dressed for the season. For Christmas it has pine garland with red bows along the railing, twinkling coloured lights around the window, and a wreath on the door. The decorations sit in one group in the scene, so they can be switched off after the holidays and back on next year.
- Moving the pointer onto anything clickable (buttons, list rows, the rail, the wallet pill), on the main menu or in the game, plays a small, soft "bloop". Clicking it plays a rounder, louder bloop. Both vary slightly in pitch each time. Disabled things stay silent. Like the lantern, the sounds are made in code for now.

## Units

Sizes are shown in US customary units everywhere in the game.

**Decided**

- Players see US customary units: pounds and ounces for weight, feet and miles for distance, square feet and acres for area, gallons for liquids such as water, and degrees Fahrenheit for temperature.
- Gallons are for liquids only. Solid goods are measured by weight.
- The server keeps exact whole-number metric amounts (grams for weight) and the client converts them for display, so the rules never round.

**Proposed**

- Under a pound, weights show in ounces ("6 oz"); from a pound up, in pounds with one decimal ("2.6 lb").

## Technology

Unity builds the game client for PC, and the world simulation runs on servers the project owns. Unity draws the world and sends player actions, and the server is the source of truth. Technical detail lives in [architecture.md](architecture.md).

**Decided**

- Unity for the client, on PC.
- Power, water, the economy, mail, rent and votes run as one persistent simulation on the server, not inside Unity.
- The server is written in Go. The simulation ticks slowly and has no twitchy combat, so it needs no game engine, and owning the backend keeps the game independent of Unity's own hosting services.
- The world is saved to a database, so plots, crops and where players stand survive server restarts. SQLite for now.
- Players sign in with Steam. Starting the game with Steam running signs you in and loads your profile; there is no separate account or password. Your Steam account is your Porchlight account.
- Without Steam, for local development, players sign in with a development identity instead.
- The servers are rented from DigitalOcean.
- The game is distributed on Steam, Windows first. Every night the latest Windows client is built and uploaded to a private Steam branch for testing.

**Proposed**

- One server process hosts many neighborhoods, each running independently, rather than one process per neighborhood.
- The database moves to PostgreSQL later.
- The first hosted server is one machine in San Francisco for testers. Players connect to it over the internet instead of a local server. See *Hosting and deployment* in the architecture doc.
- A username and password sign-in, alongside Steam, for players not on Steam.
- Glance mode turns on Unity's Run In Background setting, lowers the frame rate to save GPU, and uses a few Windows API calls to stay on top.

## Open questions and next steps

The biggest open question is how deep the house itself goes. The rest are choices about which proposals to adopt.

- [ ] House depth: decorating and furniture, building and rearranging rooms, or both? For now the inside of a house is the House window, not a place you walk around (see *World structure*). Bigger houses, capped by each plot's size class, are decided (see *World structure*).
- [ ] Rules and timing for moving between neighborhoods.
- [ ] What the post office does: what its mail queue shows and which duties the counter handles (see *Mail, trading and markets*).
- [ ] What the shed holds, and how much a garden robot's rules can express.
- [ ] Which **Proposed** items to adopt, section by section.
- [ ] Check trademarks and Steam listings for the name Porchlight before investing in branding.
- [ ] Pick the first production chain to prototype end to end.
- [ ] The list of skills, and which of them have certificates.
- [ ] Rethink pricing across the economy once more systems use money. The prototype prices are placeholders until then.
- [ ] Finish the art direction: palette, scale and polygon budgets. The overall style is settled: Two Point Museum is the target (see *Art direction*). Character proportions may need revisiting to match it.
- [ ] Decide how models are made beyond scripts once the game needs it: freelance artist, AI tools, or both. Scripts carry on for now (see *Art direction*).
- [ ] React to the first character model and its walk and jump, then build the rest of the in-game slice: appearance on the server and a simple customization window. It animates with a skinned rig (see architecture.md).
