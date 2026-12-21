# Wirenook Adventure Tools

Hand tools for exploring VRChat worlds with a group: a laser pointer, a
megaphone, a flashlight, a lantern, and notices that appear on everyone's
screen. The flashlight and lantern each come in a second build that shines
a real light and can be left standing in the world.

Also three things for whoever runs a game or watches one, tragedians and
the audience: an
[invisible switch](#the-invisible-switch);
[presence](#presence), which decides for each person in the room whether
they see you and whether they hear you; and
[the game master's kit](#the-game-masters-kit): dice, a pause, zone
markers, a pointer, a portal and a skeleton key.

Package: `net.wirenook.adventure-tools`. Needs the VRChat Avatars SDK 3.10.6
or newer, [Modular Avatar](https://modular-avatar.nadena.dev/),
[`net.wirenook.assets`](https://github.com/CassidyPrather/wirenook-assets),
[`net.wirenook.world-sync`](https://github.com/CassidyPrather/world-sync) and
[`net.wirenook.selective-animation`](https://github.com/CassidyPrather/selective-animation).

## What is in it

Drag a prefab onto an avatar; Modular Avatar adds its menu entry, parameter
and animator at build time. Each tool works on its own, and
`Wirenook Adventure Tools` puts the plain ones behind one "Tools" menu
entry. `Wirenook Adventure Tools (Real Flashlight)` and `(Real Lantern)`
are the same set with that one tool as a real light and without the other.
`Wirenook Adventure Tools (Event)` is the plain set for whoever is leading a
group: its laser pointer can ping, and it adds the beacon.

| Prefab | Hand | What it does | Synced bits | Rank cost |
| --- | --- | --- | --- | --- |
| `Wirenook Laser Pointer` | Right | A beam from the pointer's tip to whatever it hits, with a dot on the surface. | 1 | 1 raycast |
| `Wirenook Laser Pointer (Ping)` | Right | The same, and a click leaves a marker on the spot it points at for four seconds, with a chirp. | 2 | 1 raycast, 1 mesh, 1 material slot, 1 audio source, 1 constraint |
| `Wirenook Megaphone` | Right | A megaphone with pulsing sound waves and a two-tone bleep when raised. | 1 | 1 audio source |
| `Wirenook Flashlight` | Left | A torch with a visible beam. It does not light the world. | 8, shared | none |
| `Wirenook Lantern` | Left | A lantern that swings from its handle and glows. It does not light the world. | 8, shared | 1 PhysBone |
| `Wirenook Flashlight (Real Light)` | Left | The torch with a real spotlight. Can be placed in the world. | 58 | 1 light: the avatar ranks **Poor**; 1 mesh, constraints and contacts |
| `Wirenook Lantern (Real Light)` | Left | The lantern with a real point light. Can be placed in the world. | 58 | 1 light: the avatar ranks **Poor**; 2 meshes, 1 PhysBone, constraints and contacts |
| `Wirenook Beacon` | | A pin over your head that shows through walls, and an arrow in everyone else's view that points the way to you when the pin is out of it. | 1 | 1 mesh, 1 material slot; bounds of 160 m while it is on |
| `Wirenook Notice` | | Eight notices ("Portal dropping", "Respawn", ...) shown on the screen of everyone who can see you, with a chime. | 8 | 1 audio source, 1 mesh, larger bounds |

Tools appear with a small pop and shrink away rather than blinking in and
out. That is not only for looks: they are toggled by scaling a bone, so
their renderers never switch off, and an optimiser such as
[Avatar Optimizer](https://vpm.anatawa12.com/avatar-optimizer/) can merge
every tool into the avatar's main mesh.

### Fitting the tools to your hands

Avatars agree on which bone is the hand but not on which way its axes
point, so the tools ship without a pose. After placing them, select the
avatar in the scene and run
`Tools > Wirenook > Assets > Fit Hand Grips To Selected Avatar`. It reads
your finger bones and seats every tool so that it points where the fingers
point. Adjust the `Grip` object under each tool's `Mount` by hand from
there if you like.

Under the grip each tool's model sits on a `Hold`, which is how it lies in
the hand, apart from where the hand is. The megaphone's is a quarter turn
about the fingers' line, so that its handle goes down through the fist and
the horn stands on top; without it the handle lay along the palm and the
megaphone was on its side. The laser pointer's tips it toward the palm.

### Laser pointer

Uses the SDK's `VRCRaycast` (version 1.1), which runs on every viewer's
own client, so the beam length needs no synced parameters. It reaches 30 m
and hits world geometry and other players.

**Its angle.** The beam does not leave along the fingers. A hand on a
controller holds it tipped, and VRChat's own menu laser leaves the
controller along its barrel, well below where the knuckles point; a pointer
laid along the fingers aimed high of where the hand felt it was pointing.
So the pointer is tipped 35 degrees toward the palm. That number is an
estimate and differs between controllers: the `(Ping)` build has an "Angle"
dial for it, from 0 (along the fingers) to 70 degrees, saved and synced (8
bits), so that everyone sees the beam where its owner does.

**Ping.** In the `(Ping)` build, closing the right hand into a fist while
the pointer is out (a trigger pull, on most controllers) stands a marker on
the spot the dot is on: a gem over two rings, with a thin column above it
to find it by from across a room. It lasts four seconds. The menu has a
"Ping" button as well, for controllers that track fingers and so never make
a fist by themselves, or always do. A ray that hits nothing does not ping.
The `(Ping)` build carries a `WirenookHandClaim` for the right hand while
the pointer is out: an avatar that reads those shows no facial expression
for that hand's gestures meanwhile, so the fist that pings is not also a
face.

One synced bit says "ping now", and every viewer's client stands the marker
where its own copy of the laser's dot is when that bit arrives. Hold the
hand still through the click and that is the same spot for everyone. Click
while sweeping and each viewer's marker lands wherever the dot had got to on
their screen, a network delay later. A marker that agreed exactly would need
a synced position (see `net.wirenook.world-sync`): sixty-six bits, and more
than half a second before it showed.

The marker stays put while the hand moves on, so it cannot be part of the
avatar's mesh. That is one mesh and one material slot, which is why the
plain build exists.

### Beacon

`Wirenook/Beacon` draws two things for everyone but you. A pin stands over
your head, in front of everything, and never gets smaller on screen than
about a twenty-fifth of its distance, so it can be picked out across a
large world. When the pin is out of someone's view, an arrow near the centre
of their view points the way to turn; for someone behind them it points
sideways, the way people turn round. Both fade out within three metres, where
they would only be in the way, and stop at 80 m. The pin stands upright in
the world: a viewer who tilts their head sees it stay level with the
ground, not turn with them (the arrow keeps to the view, because it says
which way the view must turn). The arrow does not draw in
mirrors, handheld cameras or screenshots. Both are drawn from distance
functions in the shader; there is no texture.

Unity only draws a mesh whose bounds are in view, and the arrow is for
exactly when you are not, so the mesh's bounds are 160 m across. The object
rests switched off and scaled to nothing, which makes those bounds a point:
an avatar with the beacon off is no larger to cull or to rank than one
without it. While it is on, viewers within range draw two triangles for it
wherever they look.

### Flashlight, lantern and real light

Both are held in the left hand and answer to one shared parameter, so with
both on an avatar only one is out at a time: taking one out puts the other
away.

VRChat ranks an avatar with any light on it as Poor, enabled or not, and
with two as Very Poor. The plain builds therefore draw a beam cone and a
glow without lighting anything. The Real Light builds leave that geometry
out and shine an actual light, for when you need to see in a dark world and
accept the rank: a spotlight in the flashlight, a point light in the
lantern. Put at most one of them on an avatar. They cannot share a light,
because a light's type cannot be animated and a spotlight cannot stand in
for a point light.

A Real Light build has a "Place" switch that leaves the tool where your
hand is, lit, and picks it up again. The placed position is synced (see
`net.wirenook.world-sync`), so people who arrive later see it where you
left it. Putting the tool away picks it up too. The plain builds cannot be
placed: they are part of the avatar's mesh, which is what keeps them free
in performance rank, and a merged mesh disappears whenever the avatar is
out of view.

### Screen notices

`Wirenook/Screen Notice` is a small shader that draws a card a fixed
distance in front of each viewer instead of where its mesh is. In VR it is
placed from the midpoint between the eyes, so it sits at a real depth
rather than flat on the lenses. It stays level with the ground when the
viewer tilts their head to one side, as a sign held up in front of them
would; only for someone looking nearly straight up or down, where the
world has no level to give, does it turn with the view. The card a pause
shows (`Wirenook/Stage Notice`) does the same. It does not draw in mirrors, handheld
cameras or screenshots, nor for viewers further than 30 m away, and it
hides itself if a viewer's safety settings block your shaders.

A viewer only sees the card while your avatar is roughly on their screen:
Unity does not draw a mesh whose bounds are out of view, and the bounds are
as large (3.6 m) as VRChat's Good rank allows.

Picking a notice fades it in, shows it for about four seconds and fades it
out, then your own client clears the choice. Switching it off early, or
picking another, skips straight to the fade-out; a card that is still
fading in finishes that first. The cards are drawn from `Textures/notices.json` by
`tools/notice_atlas.py`; add your own by appending to that list and
rebuilding.

`Wirenook Notice (Roleplay)` is a second set, for running a scene ("Cards
up", "Cards down", "Your turn", "One at a time", "Time passes", "Short break", "Gather round"), from
`Textures/notices-roleplay.json`. It is called "Say" in the menu and has a
synced number of its own (`WN/Say`), so an avatar can carry both.
`Notices.Build` in `Editor/Notices.cs` makes a set from a list.

### Android and iOS

In a build for Android or iOS (see `net.wirenook.assets`), every tool is
kept except the notices and the beacon, which are drawn by custom shaders
that mobile avatars may not use. The tools get VRChat's mobile shaders and lose their
sound, and a Real Light build loses its light, since VRChat disables audio
sources and lights on mobile avatars: the tool is still held and can still
be placed, dark. Parameters stay as they are, so the avatar syncs the same
way on every platform.

## The invisible switch

| Prefab | What it does | Synced bits | Rank cost |
| --- | --- | --- | --- |
| `Wirenook Unseen` | "Invisible" in the menu: nobody else's client draws the wearer, or anything they wear or hold. | 1 | none |

`Wirenook Unseen` puts one entry in the menu, "Invisible". While it is on,
nobody else's client draws your figure: your body, what you wear and what
you hold, nor shows your nameplate. It is one synced bit, one animator
layer and one constraint, so it costs an avatar nothing in rank, and it works the same
on PC, Android and iOS.

- **What you have set down in the world stays.** A campfire, a seat, a
  portal, a course of shapes, a lamp left standing: anything placed
  through a synced anchor or a placer of `net.wirenook.world-sync` stands
  apart from your figure (`WirenookApart`, `net.wirenook.assets`) and is
  drawn as it was, for everyone. Whether such a thing is shown is its own
  feature's to say, and nothing of yours: a course that has not been
  revealed is hidden by the course. A lamp you are still carrying goes
  with you, and comes back into view if you put it down.
- **You see yourself as a spectre while it is on**, made of light in your
  signature colour, hands and all, and so does a mirror: that is how you
  know it is on. Before, your own client drew you as ever and the menu
  entry was the only sign.
- **A spectre has a look, and an avatar may choose it.** The light in
  climbing bands is the hologram, and what an avatar gets unless it says
  otherwise. There are two more in the avatar's toon shader (see
  `_WirenookSpectralLook` in `net.wirenook.assets`): a utilitarian one, a
  figure in dots of stage black with level marks in the signature
  colour, for someone who works a scene and is not in it; and the mist,
  pale drifting cloud with golden motes. An avatar names its look with a
  `WirenookSpectralLook` on its root (0, 1 or 2); every spectre and
  apparition this layer draws is then in that look, the wearer's own view
  of themself and the tragedians' view of someone backstage alike. On
  Android and iOS a spectre is one material, whatever the look.
- **A trick that makes the wearer vanish is hidden by this layer too.**
  The vanishing act of `net.wirenook.party-tricks` writes `WN/Vanished`
  on every client for itself; while it is up nobody else is shown the
  wearer (the tragedians excepted, as with the switch), and the wearer
  sees themself as mist, whatever look the avatar has chosen.
- **On an avatar that is backstage itself** (one with
  [presence](#presence): a tragedian's or the audience's), the
  tragedians still see you, as a spectre. They are never hidden from.
- **Your nameplate goes with you, and so does your voice.** Nobody who is
  not shown you sees your name or hears you. VRChat hangs both on the head
  bone, and the layer moves that bone out of reach on their clients, the
  way [presence](#presence) does for someone who is not to be heard; what
  is said there about leaning on it (VRChat may change it, and may not like
  it) holds here. It comes back when you do. Someone looking the other way
  as you come back goes on not hearing you until your place is in their
  view. While you are away (AFK) it is left alone. To have the name and
  the voice stay, set `PresenceBuild.HidesNameplate` to false and rebuild.
  Not yet tried in a client.
- **It never switches a renderer off.** VRChat runs the animator of
  somebody else's avatar only while one of its renderers is in view, and
  a renderer that is switched off never is: an avatar that switched all of
  them off could not switch them on again, and stayed gone on that
  client. That is what the first version did, on 2026-11-27. Now every
  renderer stays on, in its place and with its bounds, and is given a
  material that draws nothing (`nothing`, in `net.wirenook.assets`: VRChat's
  additive particle shader with a black texture, which Android and iOS
  allow). The build does that once Avatar Optimizer has merged what it
  will (`WirenookRenderers.StayOn`); until then the layer switches a
  stand-in for every renderer on and off, so the optimiser treats them
  alike. Nothing else on an avatar may animate whether a renderer is
  enabled, or its materials; tools are shown and hidden by scale.
- **So a change reaches a viewer when the avatar's place is in view.**
  Someone looking the other way as you switch is told when they turn.
- **A real light you are carrying is put out too**, for everyone but
  you, and its lamp goes from view with your hand: the flashlight and
  lantern of the Real Light builds read the same switch. One you have
  placed in the world stays lit and stays drawn.
- **Every avatar starts undrawn for a tenth of a second** after it loads,
  on every client. That is for avatars that load hidden from most people
  (below): what says so is itself worked out a frame or two after
  loading, and nobody is to see the avatar on the way.

The same layer is where the avatar is drawn as a spectre or an
apparition (below) for anything that asks: it is the one place that says
what each renderer's slots hold.

In [cass-avatar](https://github.com/CassidyPrather/cass-avatar) every
variant of every avatar carries it, by rule, like the "AFK" switch.

## Presence

`Wirenook Presence` lets its wearer choose **who sees them** and **who
hears them**, separately, and each viewer's own client works out which
side of each choice it is on. It is for the people who run a game and the
people who watch one, and it comes in two, one for each side:

- **Tragedians** are everyone behind the scenes: whoever narrates unseen,
  steps out to speak to one player, plays a part, or is there for
  everyone. `Wirenook Presence` is theirs, and nothing of it is held back.
- **The audience** watches. `Wirenook Presence (Audience)` is theirs: no
  choosing, just being seen by each other and not by the
  players.

![Who sees and hears whom](Documentation~/presence-diagram.png)

Needs [`net.wirenook.selective-animation`](https://github.com/CassidyPrather/selective-animation)
(the pointer and the latch a tragedian chooses people with) and the
invisible switch on the same avatar.

**The editor checks what it can of it** (see
[What has and has not been checked of presence](#what-has-and-has-not-been-checked-of-presence));
the beacons it now rests on have not run in VRChat.

| Prefab | Loads as | Synced bits | What counts for rank |
| --- | --- | --- | --- |
| `Wirenook Presence` | a tragedian, backstage: seen and heard there only, watching the audience, not seen by it, undrawn as it rests | 10 | 2 raycasts, 6 constraints, 2 contacts; on PC the reticle's and the eye and ear's shapes, joined to the avatar's mesh |
| `Wirenook Presence (Audience)` | one of the audience: seen and heard by the audience and by tragedians who watch it, undrawn as it rests | 2 | 4 constraints, 2 contacts; on PC the eye and ear's shapes |

A tragedian's ten bits are six of presence's own (two for each choice,
one for each audience switch) and
the selector's four (aim, mark, unmark, clear). The audience's two are one
for each choice.

### The sides

**Tragedians always see and hear each other**, whatever anyone has chosen
and whether or not anyone has switched invisible. **The audience always
sees and hears the rest of the audience.** Between the two sides there
are two switches, both a tragedian's, in Menu ▸ Presence ▸ Settings:

- **See the audience** (on until first switched): the tragedian sees and
  hears the audience. Off, the audience is gone for them, which unclutters
  a scene.
- **Seen by the audience** (off until first switched): the audience sees and hears
  the tragedian as backstage does, whatever the tragedian shows the
  players. The invisible switch still hides them from the audience.

Players (anyone without presence) see and hear only what each wearer
chooses to show them, below.

### A tragedian's two choices

Each of "Shown to" and "Heard by" is one of:

- **Everyone.**
- **No one.** Nobody in the room but backstage (and the audience, with
  "Seen by the audience" on).
- **The chosen.** That, and whoever the wearer has pointed at and marked
  (Menu ▸ Presence ▸ Choose: aim with your head, hold Mark on someone
  until the reticle shows a green disc; Unmark and Clear all undo it. The
  selective-animation README has the details and the limits: who is
  chosen is held on each viewer's own client, and is lost when their
  copy of your avatar reloads).

**Speaking to the chosen never silences you for the audience.** While
"Heard by" is the chosen, the audience hears you too, as it would if you
were heard by everyone: whatever you say to a player is part of the
scene they are watching. It does not change who sees you.

Five pairs are presets, and **a tragedian first loads Backstage**:

| Preset | Shown to | Heard by | For |
| --- | --- | --- | --- |
| Everyone | everyone | everyone | being there |
| Backstage | no one | no one | watching, or setting a scene up, unnoticed |
| Narrate | no one | everyone | a voice from nowhere |
| Whisper | no one | the chosen | a word in one player's ear |
| Appear | the chosen | the chosen | being there for one player and not the rest |

**The menu shows what is on.** Menu ▸ Presence has the five presets, each
a switch that stays lit while its pair is the one in force, however it
came to be; "Settings", with "Shown to" and "Heard by" as six switches of
which one of each is lit, and the two audience switches; and "Choose".
A pair that is no preset leaves every preset dark.

### The audience's two choices

Menu ▸ Presence has "Shown to everyone" or "Shown to the audience", and
"Heard by everyone" or "Heard by the audience". It first loads shown to
and heard by the audience. The audience has nobody to choose.

### What is remembered

**Presence loads as you left it, unless you were shown to everyone.**
Then it loads as it first did (a tragedian Backstage; the audience
shown to and heard by the audience), so that changing into the avatar
never shows you to a room that you meant not to see you. Heard by
everyone and shown to no one (Narrate) is remembered: you are still
unseen. A tragedian's two audience switches are remembered as they were
left; neither touches what players see.

Who you had chosen is not remembered: it is held on each viewer's own
client, and goes when they load your avatar again.

The settings are kept in two saved numbers that only the wearer's client
has, and are put back from them half a second after the avatar loads.
Until then, and to everyone else, you are as the avatar first loads.
The four synced bits that carry the two settings to everyone else are
never saved.

### What a viewer gets

- **Not shown to you:** nothing of the avatar is drawn (this is the
  invisible switch's layer, told by presence).
- **A spectre**, for the wearer's own side and the wearer, while the
  wearer is shown to no one (or has switched invisible): the avatar is
  made of light in the wearer's signature colour (`net.wirenook.assets`),
  so that in a room full of tragedians and audience it is plain at a
  glance who the players cannot see. The wearer sees their own hands that
  way, which is how they know. On PC the avatar's own shader draws it,
  with bands of light climbing through it and every other pixel left out
  so the room shows through. On Android and iOS it is a flat shape of the
  same coloured light.
- **An apparition**, for the wearer's own side and the wearer, while the
  wearer is shown to the chosen: the avatar whole, with the spectre's
  bands of light over it and nothing see-through. It is less than a
  spectre on purpose: the wearer is partly there, seen by some players,
  and a tragedian who is visible by mistake stands out among the ones who
  are hidden.
- **An apparition**, too, for someone chosen who is not on the wearer's
  side, whenever the wearer is shown to the chosen or heard by the
  chosen: what they see or hear of this person now, the rest of the room
  does not. On Android and iOS, which have no shader to draw it, an
  apparition is the avatar as it is.
- **Not to hear the wearer:** silence, and no nameplate. See below.

### Over their heads: the eye and the ear

Over the head of everyone who carries presence stand an **eye** and an
**ear**, and only other people who carry presence see them. They answer,
for you: does this person see you, and do they hear you?

- **Green:** yes.
- **Orange:** if you have chosen them. Who is chosen is held on their
  client alone, so yours cannot tell.
- **Red, struck through:** no.

So a tragedian standing among players can look at another tragedian, or
at someone in the audience, and know what they get of them, without
asking. The answers are the ones the other person's client reaches (the
checks hold the two against each other for every pair of settings). On
Android and iOS they are left out, like the reticle: they are drawn with the
reticle's material, which the mobile ranks have no slot for.

### How each copy knows who is looking

Every avatar with presence carries two **beacons** and two **watches**,
all held at the world's origin by a constraint whose source is a prefab
never placed in a scene (VRLabs' World Constraint technique), so that
everyone's are in one place however far apart people stand:

- A beacon is a contact sender that is **local only**: it exists on its
  wearer's own client and nowhere else. It stands at a distance from the
  origin that says what its wearer is: a tragedian or one of the
  audience, whether they watch the audience, and what the other side gets
  of them (ten places for one beacon, five for the other).
- A watch is a proximity receiver whose parameter is not synced, so every
  client works it out for itself, and which ignores its own avatar.

On your client the only beacons there are yours. So every copy of
everyone else's avatar on your client reads, from how near your beacon
is, what you are; and on the client of someone without presence there is
no beacon at all, and the watches read nought. That is all the eye, the
ear and the two sides rest on. On 2026-11-28 this replaced the circle of
selective-animation that backstage had been, which could say "a member"
and nothing more, for one contact more.

A beacon is a courtesy, not a lock: an avatar built with the tag is
believed. VRChat fixed a bug in 2025 where local-only contacts were
dropped from an avatar when someone else in the room had worn the same
one; if the sides stop knowing each other when two people wear the same
avatar, that is where to look.

### How "heard by" works, and what it costs you

An avatar cannot mute its wearer. VRChat does put a player's voice at
their avatar's humanoid head bone, though, so on the client of each
person who is not to hear the wearer, presence moves that bone two
thousand kilometres straight up (a world can raise how far a voice
carries to a million metres at most). Their own client never moves it.

- **This only works on a rig built for it**: one whose humanoid head bone
  carries nothing, with the head people see on another bone that follows
  it (`WirenookFreeHead` in `net.wirenook.assets`; the `meta` avatar of
  cass-avatar is one). On any other avatar the build leaves the mover
  out and says so, and "Heard by" then does nothing.
- **The nameplate goes with the voice.** VRChat hangs it on the same
  bone. To someone who cannot hear you, your name is not there either.
- **It is unintended behaviour.** VRChat documents no way to move a voice,
  and may change where it puts one. If it does, "Heard by" stops working
  and nothing else does.
- **Check VRChat's rules before using it outside a game everyone has
  agreed to.** An avatar that hides its wearer's nameplate may be against
  the Community Guidelines; this package's author could not confirm the
  wording. Among people who expect an unseen game master it is the whole
  point; among strangers it is at best rude.
- **A viewer who has your avatar's animations switched off hears you**,
  and sees you, unless the avatar rests undrawn: both prefabs do, so a
  tragedian or a member of the audience stays unseen even then.

### Building on it

Other features can ask each viewer's client what it was told, in their
own animators. These are animator parameters, written by animation or by
a receiver on every client for itself; none is synced, and on an avatar
without presence they rest at nought.

| Parameter | Kind | On a client where |
| --- | --- | --- |
| `WN/Hidden` | float | above a half: presence says the avatar is not drawn |
| `WN/Spectral` | float | 1: presence says it is drawn as a spectre; a half: as an apparition |
| `WN/Muted` | float | above a half: the wearer is not heard |
| `WN/Vanished` | float | above a half: a trick has made the wearer vanish (written by the trick, not by presence) |
| `WN/Drawn` | float | how the invisible switch's layer is drawing it, all told: 0 not at all, 1 as it is, 2 a spectre (the mist of a vanished wearer is one), 3 an apparition |
| `Presence/Viewer/Who` | float | the viewer's "who" beacon, read by nearness: see `PresenceModel.WhoLevel` |
| `Presence/Inner` | float | above a half: the viewer is on the wearer's side |

`WN/Unseen` is the invisible switch's own synced bool. In code
(`Wirenook.AdventureTools.Editor`), `Presence.DrawnHere`,
`Presence.NotDrawnHere`, `Presence.SpectralHere`, `Presence.ApparentHere`
and `Presence.HeardHere` are those as audiences (see selective-animation),
the first two with the switch counted in; `Presence.BackstageHere` is the
tragedians and the wearer, for something only backstage should see, and
`Presence.ViewerInAudience` the audience. A renderer needs none of them:
whatever the avatar draws is hidden with it. They are for what is not a
renderer, as the real lights do it.

`Presence.Configure(root, options, reticleMeshPath, signMeshPath)`
puts presence on a prefab of your own: `PresenceOptions` has the side,
what it loads as, whether it rests undrawn and the selector's options.

### What has and has not been checked of presence

Checked in the editor (`Tools > Wirenook > Adventure Tools > Verify Presence`):

- **The rule against a model of itself.** `PresenceModel` is who sees and
  who hears in plain code, with tests of its own. The eye and the ear are
  worked out from a beacon's level and held against the rule itself, for
  every pair of sides and settings. The generated animators are then
  played for each kind of viewer (the wearer; a tragedian watching the
  audience or not; one of the audience; a player; each of those chosen)
  under every way the settings can stand, and what they do is held
  against the model: what they tell the invisible switch, how much of a
  spectre, whether the head is moved and never the wearer's own, where the
  wearer's own beacons stand, and
  what the eye and the ear say for every level a viewer's beacons can
  stand at.
- **The invisible switch** played for the wearer, a stranger, and a
  viewer at every beacon level, alone and told things by presence: what
  it draws in each case, and what it gives the avatar's shader.
- **Loading.** A stranger's client is told a wearer who loads hidden is
  hidden from the first frame on, and the invisible switch draws nothing
  before it has been told.
- **What is remembered**, with the wearer's drivers carried out: loading
  with every pair of kept settings puts back what the rule says (as left,
  or as first loaded where that was shown to everyone), the synced bits
  and the lit preset with them, and the wearer is never shown to everyone
  on the way; and every pair of settings keeps what the rule says for
  next time.
- **The wiring**: the synced bits, the defaults each prefab loads with,
  which parameters and menu entries are saved,
  the head's mover (inactive at rest, far enough), the beacons (local
  only, at the origin) and the watches (every client's, by nearness, not
  their own avatar's), the mobile spectre's shader, the eye and the ear
  hidden at rest.
- **In a build** (cass-avatar's `verify`): the switch's layer reaches
  every slot of every renderer the optimiser left, by its material and
  never by switching it off; some renderer of the figure's size stays on
  whatever the animator does; the mover's target is the humanoid head
  bone, nothing hangs under that bone, and on mobile no animation swaps
  in a shader VRChat refuses.

Not checked, because only a client can: **that a proximity receiver reads
a local-only beacon from another avatar as the level it stands at** (the
two sides and the eye and the ear rest on it; the levels are 0.08 apart
in what it reads, with half that either side to spare); that a voice and
a nameplate follow the head bone and are gone at that distance; what the
spectre and the apparition look like in a headset (every other pixel left
out may shimmer); the menu's switches staying lit, which is drivers the
editor does not run; that VRChat has put back saved numbers within half
a second of loading (if it has not, presence loads as it first did, and
nothing is remembered); and the pointer, for which selective-animation has a
probe to wear.

## The game master's kit

`Wirenook Game Master` is everything for running a scene, behind one
"Tragedian" entry in the menu: dice, a pause, zone markers, a light and
a laser on the fingertip, a portal with two ends, a skeleton key for
contacts, and notices for a table. It is one prefab because its parts share
three things: the stage that everything left in the world stands on, the
pointer it is aimed with, and two meshes made in code.

Everything it shows is in the wearer's
[signature colour](https://github.com/CassidyPrather/wirenook-assets), on
every platform, where the avatar has the dial for one.

| Tool | Menu | What it does | Synced bits |
| --- | --- | --- | --- |
| Dice | Dice ▸ | A coin, 1d6, 2d6, 1d20, 2d20, for everyone or in secret. | 21 |
| Pause | Pause ▸ | A ring dropped where you stand, with a dashed band round its edge at waist height; for the people inside, the rest of the world slowly goes dark and a card says "paused" for ten seconds; the people outside see the same card as a sign over the ring. | 1 of the stage's |
| Effect blocker | Block obnoxious effects | For everyone within 25 m, the world darkened and greyed, and other avatars' particles and screen-space effects covered over. PC only. | 1 |
| Zones | Zones ▸ | Three spheres to set down, sized by a dial, for everyone or for backstage only. | 3, and 3 of the stage's |
| Pointer | Pointer ▸ | A light on the index fingertip, and a laser from it. | 3 |
| Portal | Portal ▸ | A door, and where it leads: a second spot, or you. | 2 of the stage's |
| Skeleton key | Key ▸ | Sends any one of VRChat's nineteen trait tags, and shows which it feels. PC only. | 9 |
| Roleplay notices | Say ▸ | Seven cards for a table ("Cards up", "Your turn", ...). PC only. | 8 |
| The stage | Clear all | Sets all of the above down in the world, in the same place and facing the same way for everyone, and carries a value for each thing (the sizes). | 73 |

124 synced bits in all, of the 256 an avatar may have. The four sizes
ride the bus for eight bits between them, and the headings of all six
things for eight more (below). What it costs in
rank, on PC: one raycast, 20 contacts that count (the key's) and 9 that run on the wearer's client alone, 24
constraints, one station, four audio sources, two skinned meshes with
five material slots between them, a trail and the notices' card, and
about 11,700 triangles, of which half are the shapes only PC draws. On
Android and iOS it is one skinned mesh in one material, about 6,000
triangles, one raycast and no contact. On the `meta` avatar of
[cass-avatar](https://github.com/CassidyPrather/cass-avatar), with
presence, flight and a seat as well, that comes to Medium on every
platform.

Effects of your own, set down and sized like zones, can be added to the
kit without code: see [Effects of your own](#effects-of-your-own).

### Setting things down

Zones, the pause and both ends of the portal stand in the world, where
you put them, for everyone, including whoever arrives later. All of them
ride one anchor bus of
[world-sync](https://github.com/CassidyPrather/world-sync), which is why
six things cost the synced bits of one position.

Pick "Aim" for a thing and you alone see it, as a hologram (a spectre in
your signature colour; solid on Android and iOS, whose shaders cannot),
riding the spot your pointer is on: the laser's dot, or a step in front of you when it points at
nothing. Nobody else sees the laser while you aim, either: it is cast and
drawn for you alone.

**Two hands.** The pointing hand aims, and turning it over turns the
thing: back of the hand up, it faces the way you do; thumb up, it faces
you; a quarter turn of the wrist is half a turn of the thing. A mark on
the ground shows which way it will face. A red button floats a hand's
breadth over the wrist of the pointing hand, drawn for you alone and only
while you are in VR: it follows that wrist about, but stays level while
the hand turns over. Push
the other hand into it and the thing stays. No gesture is read for any
of it.

The button wants a deliberate push. It cannot be pressed in the first
third of a second of aiming, nor by a hand that was already in it when
the aiming began until that hand has come out; a hand has to come most
of the way into it, and a graze does nothing. It clicks, sinks under the
hand and turns white while the thing is being stored.

About two seconds after the press everyone sees the thing. In between,
your client measures the spot and the heading, the bus reads them out
ahead of their turn, and only then is the thing switched on, so nobody
is ever shown a thing where it used to stand. "Shown" switches it off
and on again without moving it, and "Clear all" takes everything away.
"Light", beside it, is how bright everything set down is drawn where the
world has no VRC Light Volumes: eight steps, the same for everyone
(world-sync's README has why).

**Headings.** Things stand upright and turn about the vertical, the
same way for everyone and for whoever arrives later: the bus carries a
heading for each thing (world-sync's README has how), eight synced bits
for all of them, in steps of about a degree and a half. A thing "at
feet", like the pause, faces the way you do. Of the things the kit sets
down, the portal's two ends show it, with an arrow on the ground; a zone
and the pause are round.

**At a desk.** The same kit serves someone without hands to aim with,
and knows which it has by VRChat's own `VRMode`: the ray leaves from
between the eyes and runs the way they look, "Set down" on the page a
thing is aimed from places it, and the thing faces them until "Turn it"
beside that turns it. No hand is read there at all: neither the wrist
for the turn nor a hand that an emote brings to where the button would
be. Every copy of an avatar is told its wearer's `VRMode`, so a viewer
sees the laser leave from the head as well.

In VR nothing is taken away and nothing moves: the ray, the button and
the wrist are as described above. "Set down" and "Turn it" are the last
entries of the pages they are on (each zone's, which has no "Turn it"
since a zone is round, and the portal's), and they work in a headset
too: "Set down" is a second way to press, and the dial turns the thing
on top of the wrist. Until 2026-12-11 the kit for a desk was a prefab of
its own, `Wirenook Game Master (Desktop)`, for an avatar of its own.

Every thing also has **a value**, a number from 0 to 1 that all clients
read under one name: the size of a zone or of the pause. The wearer sets
it with a dial; everyone else gets it from the bus, in the thing's turn,
and ahead of its turn when it has just changed. So a turn of a size dial
reaches other people a second or two later, in steps and not smoothly,
and all the dials together sync eight bits where they used to sync
eight each. world-sync's README has the mechanism and what it costs.

### Dice

Each roll is a button. Your client draws the numbers and syncs them, so
everyone is shown the same ones: the total large, each of two dice under
it, and which dice they were. A coin says HEADS or TAILS.

A roll is shown on a board over your head that reads from in front and
from behind. With "Roll in secret" on, nobody else is shown it, unless
"Backstage sees secrets" is on too, and then the tragedians with you
are (see [presence](#presence)). You always
have a small board of your own in front of your chest, since nobody can
read a board over their own head. A roll stays up for twenty seconds, or
until the next, or "Take it down".

A public roll is shown whether or not you are: a game master who is
narrating unseen can still roll for the table.

### Pause

"Pause here" drops a ring where you stand, sized by its dial (three to
sixty-four metres, resting at twelve), with a dashed band of light round
its edge at waist height, a pause sign turning over the middle, and a
sound from the spot when it starts and when it ends, at full loudness for
the first eight metres and as loud as VRChat lets an avatar be (a boost of
10 dB). Everyone sees that much on every platform, also with your shaders
blocked: it is plain geometry. The band is there so that where the pause
ends can be seen without looking down, from inside and from outside.

On PC, for everyone whose eyes are inside the ring, the rest of the world
is put out: everything beyond the edge goes dark (93 % of its light
taken), so that what is inside is all there is to look at. What is
inside stays lit. So do you, wherever you stand: the dark leaves alone
whatever marks itself as a wirenook avatar (a stencil value its
materials write), which means other avatars from this family are not
darkened either. It is the inside face of a ball, drawn only where it is
not hidden, multiplying what is behind it
(`Wirenook/Stage Dark`): no copy of the screen and no depth texture.

The dark comes on over a second and a half, never all at once, and goes
with the ring when the pause ends.

They also get a card on their screen that says "paused", three quarters
of a metre wide. It fades after ten seconds and does not come back until
the next pause.

People outside see the same card as a sign standing over the middle of
the ring, above the turning pause sign, turned to face each of them and
larger the further off they are, for as long as the pause lasts. It is
drawn among the world's surfaces, so a wall in front of it hides it.

Who is inside is worked out in the shaders, from where each viewer's
eyes are, so it reaches as far as the ring does: no contact (which stops
at three metres) is involved. Android and iOS draw the ring and the
turning sign and play the sounds; no shader they allow can darken one
side of a boundary and not the other, or turn a sign to its viewer.

A kit built with `PauseTool.Spotlight` hangs a real light over the middle
for as long as the pause lasts. A light ranks an avatar Poor by itself,
so it is for a kit that is Poor already (the crypt's).

"Paused" ends it.

### Block obnoxious effects

One switch, for when something flashy goes off in a scene and has to be
put out at once. While it is on, everyone whose eyes are within 25 metres
of you sees the world darkened (more than half its light taken) and
mostly greyed, and the particles, see-through effects and screen-space
shaders that other avatars put up are covered over. It comes on over a
second and a half and goes off the same way, at the same pace on every
client, so the light never changes all at once. Switched off and on again
quickly, it finishes the fade it is in first.

It is a plain tool for cutting down distracting effects. It is not a
safety or medical device, and it cannot promise to catch everything: what
it covers depends on how each effect was made and on each viewer's
settings (below).

How: two materials of `Wirenook/Effect Blocker`, each on a renderer of
its own that follows you. The first is drawn just after the opaque world,
the sky and the kit's zones (render queue 2510) and before anything else
see-through, and takes a copy of the screen there (a named GrabPass). The
second is drawn last of all and lays that copy, darkened and greyed, over
the whole view, half a metre in front of each eye. Whatever was drawn in
between is covered: particles, other avatars' screen-space shaders,
see-through effects. Each viewer's own shader works out whether their
eyes are within the radius, so no contact is involved. It stays drawn
while you are invisible: the renderers stand apart from your figure.

**Last of all, and over every pixel.** The cover's material is at render
queue 5000, and its renderer has a sorting order of 32766, one below the
highest there is. Among see-through things a renderer's sorting order
outranks its materials' render queues and how near it stands, so the
cover comes after everything on a renderer left at the usual 0, whatever
queue that is in (`SortProbe` in cass-avatar tries the order in the
editor). And it tests no stencil. Through 0.3.5 it did: it left alone the
pixels marked with stencil bits 4 and 8, which the kit's cards and the
pause's dark set so as to be left as they were. But the stencil buffer is
everybody's, and any avatar whose materials left one of those bits set
was left in full colour and full light with the blocker on. A lilToon
material with a stencil set up on it (which is how many avatars show
eyebrows through hair, or cut a hole in clothing) is enough, and the
report this was fixed for was of a friend's lilToon avatar that did not
lose its colour. Which bits that avatar set was never looked at, so that
this was the cause is likely and not proven. What is shown, as a picture
in the kit's check, is that a lilToon material leaving 4, 8 or 255 in the
stencil buffer escaped the old cover and does not escape this one.

**You see it too.** VRChat works out the bounds of your own avatar
afresh from where its vertices are, rather than taking the ones the
renderer was given, and every corner of the cover sits on one point at
your chest, below your view: until 0.3.3 your own client never drew it.
The mesh now also has a triangle whose corners stand 26 metres off, which
draws nothing and makes those bounds reach everyone covered.

**The pause and the cards are drawn after it.** The pause's dark, the
"paused" card and the sign over the ring are on a mesh of their own
(`Stage Overlay`), and the roleplay and screen cards are renderers of
their own, all with the one sorting order above the cover's (32767). So
with the blocker on, what lies beyond a pause is put out on top of the
cover and the cards are drawn over it, readable. It also means a pause
now puts out other avatars' overlay effects beyond its edge, which it
used to be drawn before. Zones are drawn before the copy is taken, so
they are in it, greyed like the rest. If a client were to ignore sorting
orders, the cover would still be drawn at queue 5000 and still cover the
effects; it is the dark and the cards that would be lost under it.

What it cannot reach:

- **Anything drawn after it.** A renderer that has itself been given a
  sorting order of 32767 is drawn after the cover. Nothing has one by
  accident: it is a field Unity's inspector does not show for a mesh.
- **Opaque effects.** An effect drawn with an opaque shader (render queue
  2500 or lower), or one that takes its own copy of the screen before
  ours, is in the copy, darkened and greyed but not taken out. So is
  flashing light that falls on the world itself.
- **Post-processing and the world's own effects** that a camera applies
  after the scene is drawn.
- **Viewers who have your shaders blocked.** The blocker falls back to
  nothing for them, as VRChat's safety settings decide. So does everything
  on your avatar that needs its own shaders.
- **Android and iOS viewers.** No shader those platforms allow can take a
  copy of the screen, so the blocker is left out of mobile builds and they
  see nothing change.
- **See-through things that belong.** Glass, water and see-through parts
  of avatars are covered with the effects.

It costs one synced bit, a skinned mesh of eleven vertices and two
material slots on PC, and two copies of the screen per frame for each
viewer inside, only while it is on.

### Zones

A zone is a sphere, drawn as a ring of dashes on the ground and two
dashed arches over it, drifting slowly round. On PC it is also what was
asked for: a dashed line lying on whatever surfaces the sphere's edge
crosses, floor, walls and furniture alike, and a faint tint on everything
inside.

That needs no depth texture, which a world may or may not provide, and no
light on the avatar to force one (a light is a rank). The shader,
`Wirenook/Stage Volume`, counts in one bit of the stencil buffer the way
shadow volumes do: a ball gives the tint, and the dashes are a thin shell
of that ball cut into slices, of which every other one is kept. Three
bits are used (16, 32 and 64) and each is cleared again by the pass that
draws. It is drawn straight after the opaque world and the sky (render
queue 2501), before anything see-through.

**Flickering at a distance** was reported from a session. Rendered in the
editor from 4 to 120 metres off, a millimetre aside and a frame of drift
apart, a 3 m zone changes no more pixels than the drift itself moves, so
neither the shapes nor the counting break up with distance there. A zone
is part of the game master's avatar, though: a viewer whose VRChat hides
the avatars beyond some distance, or swaps them for impostors, loses the
zone wherever it stands once the game master is that far from them, and
sees it come and go while the game master is near that distance.

- Zones that overlap leave the overlap untinted, and dashes that cross
  cancel where they cross: everything drawn in one go shares one bit.
- Another shader that leaves those bits set (a world's own stencil
  effect) shows up as tint.

"Backstage only" shows a zone to you and the tragedians, and to nobody
else.

### Pointer

"Finger light" puts a glow on the last joint of your right index finger,
with a trail behind it on PC. With "Light when I point" on (it is, to
start with, and the choice is kept), the pointing gesture lights it too.
"Laser" adds a beam from the fingertip to a dot on whatever it meets,
world or player, thirty metres at most. Every viewer's client casts that
ray for itself from the hand as it sees it, so nothing of it is synced.
At a desk, where a hand points nowhere in particular, the ray leaves
from between your eyes and runs the way you look, for you and for
everyone watching; the light stays on the fingertip.

The ray runs the way the hand points, not the finger, so that it stays
put while the hand turns over to turn what it aims. All of it is drawn
only where you are (see [the invisible switch](#the-invisible-switch)).

### Portal

"Aim the door" and set it down: a ring standing on edge that anyone can
click, with an arrow on the ground through it the way it faces. With
nothing else set down it leads to you, a step behind wherever you have
got to, for the player who was left behind. "Aim the way out" sets down a
second end, a pad with an arrow, and the door leads there instead. The
traveller arrives standing, facing the way the arrow points (or the way
you face), and is let go of within two seconds: every two seconds the
station is switched off for a quarter of a second, which puts out whoever
is in it, so nobody is ever left held there. A click in that quarter
second does nothing. It is one of the six stations an avatar may have.

### Skeleton key

A plain key in the left hand. "Send" chooses one of VRChat's nineteen
[built-in trait tags](https://creators.vrchat.com/common-components/contacts/built-in-contact-tags/)
(Fire, Hot, Cold, Freezer, Water, Wet, Wind, Damage, DamageBlunt,
DamageSharp, Weapon, Projectile, Shield, Ammunition, Consumable,
ConsumableFood, ConsumableDrink, Brush, Dye), and the key's head then
gives that trait off to whatever it touches: a campfire of
[`net.wirenook.contacts`](https://github.com/CassidyPrather/contacts),
somebody's avatar, a world. A stone in the middle of its dial shows the
family being sent. It sends whether or not you are shown, and while it
is put away it neither sends nor feels.

Its contacts sit where the dial is, but not on the key itself: the key
pops in and out, and is shrunk to nothing on the clients that are not
shown you, and a contact grows and shrinks with what carries it. Until
0.3.3 they rode the key, so they shrank as it went away, and on a
player's client a hidden game master's key sent nothing at all. Now they
keep their reach and are switched on and off.

It also feels for all nineteen at once. Round the dial is a pip for each,
in its family's colour, in the order above, starting at the far end of
the dial and going round towards the fingers; a pip is out while
something within reach gives that trait off, which is how to find out
what a thing sends.

A sender's tags cannot be changed while it is worn, so there are nineteen
senders and one is on. Android and iOS allow eight contacts before an
avatar is ranked Poor, so mobile builds leave the contacts and the menu
entry out.

### Effects of your own

An effect zone is an effect you made (particles, a mesh, a light: any
prefab) set down and sized like a zone. Everyone it is shown to sees the
effect; only you see the zone's ring, arches and tint round it, so you
can see where it reaches and nobody else has a diagram laid over the
scene. It can also give off VRChat's standard contact tags while it
stands (Fire, Cold, Wet, Wind, ...), a sender as big as the zone.

No code is needed:

1. Assets > Create > Wirenook > Game Master Kit Recipe.
2. Add an entry under Effect Zones for each effect: a name, the prefab,
   an icon, the colour of your ring (a swatch of the wirenook palette),
   the radius at each end of the dial, and any tags it sends.
3. Press **Build kit**. The kit is written beside the recipe, as
   `<recipe>.prefab`, with what it is made of in `<recipe> (generated)`.
4. Put that prefab on your avatar in place of Wirenook Game Master.

It is the whole kit with an Effects folder added to the menu: in it, a
folder for each effect, with Aim, Shown and Size as a zone has.

**Making the effect.** Build it for a zone a metre in radius, standing on
the ground at the prefab's origin: the dial scales the whole prefab, and
the build switches its particle systems to scale with it (Scaling Mode:
Hierarchy). It is switched on only while the zone is shown, so it never
plays at your feet; a particle system set to Play On Awake starts each
time the zone appears. What it costs (particle systems, materials,
lights) counts toward your avatar's rank as anything else would, and a
build for Android or iOS can only use the shaders VRChat allows there.

A zone that sends tags is held to 3 m: no contact reaches further. Each
tag is a contact, and is on only while the zone stands for everyone.

In code, the same is `new EffectZoneTool(zones)` in a kit's list of
tools (below). The Sunken Crypt's zones of heat, cold and wind follow
the same rule: their motes for everyone, their ring and tint for the
game master alone (`EffectZoneTool.RingLayer`).

### A kit for one module

The kit is a list of tools, and a game master made for one module is the
same prefab built with more tools in the list.

```csharp
GameMasterBuild.Materials();
Stage.Prepare();
var tools = GameMasterBuild.Kit();     // dice, pause, zones, pointer, portal, key
tools.Add(new MyTrap());               // an IStageTool
GameMasterBuild.Build(prefabPath, controllerPath, meshPrefix, new GameMasterOptions { Tools = tools });
```

A tool (`IStageTool`) is asked four things in turn, every tool's first
before any tool's second:

| Step | What it does there |
| --- | --- |
| `Things(plan)` | Names what it sets down: `plan.Thing("Trap")`, or `plan.Thing("Alarm", atFeet: true)` for something dropped where the wearer stands. `value:` is what the thing's value rests at, and `rehearsed: true` makes it part of a course (below). |
| `Build(kit)` | Makes its objects. `kit.Stage.Hold("Trap", kit.Stage["Trap"])` gives a bone that stands where the thing does and rides the wearer's aim while they place it. `kit.Solid` is the mesh every platform draws (`ShapeMesh`: boxes, rings, bends, balls, slices of a ball, in swatches of the wirenook palette, of which `glow-cyan` and `cyan` follow the signature colour). `kit.Effects` is the PC-only mesh; `kit.Effect(material)` gives a slot in it. |
| `Layers(kit)` | Adds its layers to `kit.Fx`. `kit.Stage.Show(fx, name, paths, audience)` pops bones in for an audience and keeps the meshes' bounds whole meanwhile. A thing has `Standing` (on show, for a client that knows where), `Mine` (the wearer, while placing it) and `Shown` (either) as audiences, to narrow with `And` (see [selective-animation](https://github.com/CassidyPrather/selective-animation)); `GameMaster.Backstage` is the people backstage and the wearer. |
| `Menu(kit)` | Adds its parameters to `kit.Parameters` and its folder with `kit.Folder(label, icon)`; `kit.Stage.MenuAim`, `MenuNow`, `MenuShown` and `MenuSet` are the stage's controls for a thing (`MenuSet` is "Set down" and the dial that turns, which are all a wearer at a desk has to put a thing down with: call it last on every page that has a `MenuAim`, with `dial: false` where the things are round; the check fails a page without it). They bring their own icons (`aim`, `drop`, `seen`); give a folder and anything of your own an icon no other label uses ([one icon, one meaning](https://github.com/CassidyPrather/wirenook-assets/blob/main/Packages/net.wirenook.assets/Icons/README.md)). |

**A value for each thing.** `thing.Value` is a float every client has
(the stage's bus carries it): read it with `MotionTime` for a size, and
give the wearer its dial with `kit.Stage.MenuValue`. It costs no synced
bits beyond the eight the bus spends on all of them, and arrives a second
or two after the wearer changes it.

**A heading for each thing.** A bone held with `kit.Stage.Hold` is
already turned the way its thing was set down. `thing.Heading` is the
same as a float (-1 to 1 for half a turn either way), for whatever else
has to know: the crypt's rift tells its shader.

**A course, rehearsed.** A thing asked for with `rehearsed: true` is
laid out behind the scenes: set down, it stands for the wearer and the
people backstage only, until the wearer raises the stage's one synced
`Live` bit (`kit.Stage.MenuLive`) and the whole course is there for
everyone at once. A thing then has three more audiences: `Real` (it
stands, and the course is live: the only audience its contacts should be
on for), `Rehearsal` (the people backstage, before it is live, who are
to see it as a spectre) and `Shown`, which is those two and `Mine`.
"Clear all" takes the course back behind the scenes.

**Standing in for the plain kit.** `GameMasterOptions.FeatureId` and
`Replaces` are for a kit that goes on an avatar made from one that
already carries the plain kit: it names `game-master` as what it
replaces (`WirenookReplaces`), and must keep the prefix `GM`, because
the parameters of a feature that is left out of a build stay declared.

`Wirenook/Stage Volume` takes a colour of its own (`_Colour`, with
`_Own` at 1) for a volume that should not be in the signature colour.

The worked example is in
[cass-avatar](https://github.com/CassidyPrather/cass-avatar),
`Packages/net.wirenook.meta-avatar/Editor/Crypt`: a kit for a module
called The Sunken Crypt, with zones of an element, a danger zone, a
barricade, a locked chest, a pendulum and a rift, in meshes and
materials of its own, on skill checks from
[contacts](https://github.com/CassidyPrather/contacts).

`ZoneTool.Marker(kit, bone)` adds one sphere marker, a metre in radius,
to both meshes, for a tool that marks a place of its own, and
`GameMasterBuild.Sized` adds the layer that scales a bone to a dial's
radius. `ShapeMesh.Vanishing` names a run of shapes as a blendshape that
gathers them to a point, which is how the dice lose a stroke without a
bone for every stroke. `Pointer` and `Stage` can also be configured on a
prefab of your own without the rest.

The stage is world-sync's `Placer` (its README has the whole of it),
aimed with the pointer and told who sees what in audiences. The shape
collector of party-tricks and the wirenook bot's hot spring are set down
by the same thing, so they work the same way as the kit does.

Both meshes are marked `WirenookApart` (net.wirenook.assets): the
invisible switch and presence leave them alone, so a hidden game master's
zones stay. What a tool shows of the wearer's own (the key, the light) it
narrows with `Presence.DrawnHere` itself.

### What has and has not been checked of the kit

Checked in the editor (`Tools > Wirenook > Adventure Tools > Verify Game Master`),
by playing the generated animator on a copy of the prefab for the wearer's
client and one for a viewer's, with parameter drivers carried out, the
bus's readings worked out and the synced parameters copied across ten
times a second (world-sync's check does the standing-in):

- **Setting down.** A thing set down with the button is on show for
  everyone 1.8 s after the press; moved, 2.3 s; the pause, 1.9 s. A fist
  sets nothing down; nor does a hand that was in the button before the
  aiming began, nor one that only grazes it. A viewer is not shown the
  mark, the button or the beam, and does not draw the thing in hand as a
  hologram; the wearer does. The button is not out for a wearer at a
  desk, and is again when they are back in VR. At no moment is a viewer shown a thing anywhere but where it
  stood before or where it stands now. Someone who arrives afterwards has
  everything within one round of the bus (5.7 s for six things). The
  switch takes a thing away and brings it back in place; clearing reaches
  the viewer.
- **Dice.** The boards draw the right strokes for all four hundred pairs
  of two d20, for every single d20, and the right words for each roll.
  Forty throws of each roll come to numbers that roll can show.
- **Who is shown what**, for the wearer, someone backstage and a
  stranger: both dice boards under every combination of the two
  switches, a zone for backstage only, and the finger light under the
  switch, the gesture and the wearer not being drawn.
- **The key.** Each of the nineteen choices switches on its own sender
  and no other, and each pip follows its trait.
- **Facing.** The wrist's turn is doubled to within a tenth of a degree;
  a thing set down facing 123 degrees faces within 0.4 of that for a
  viewer.
- **The pause.** Its dial runs from 3 to 64 m; the dark comes on with it
  and stays as long as it does; the card has gone after 7.2 s.
- **At a desk**, which is the same kit told that its wearer's `VRMode`
  is 0: the ray is held on the eyes, on the wearer's copy and on a
  viewer's; there is no button; the thing faces the wearer whatever the
  hand reads, and the dial turns it once round from there; a hand where
  the button would be sets nothing down, and one left there does not
  stop the next thing; "Set down" places it, and a viewer has it there.
  Back in VR the ray is on the hand again for both, the dial turns on
  top of the wrist and "Set down" presses too. Every page a thing is
  aimed from has "Set down" as its last entry but for the dial, and none
  has more than eight.
- **What it carries**: the counts above, and that nothing every platform
  draws is skinned to a bone mobile builds leave out.
- **The sizes on the bus**, by world-sync's check: every slot's value
  reaches a viewer with its place, and one the wearer changes is with
  the viewer a second later.

`Assets/Validation/Editor/GameMasterPreview.cs` in cass-avatar renders
every tool, the shaders included, and each new shader compiles
(`ShaderProbe`).

Not checked, because only a client can. For each, what to do to find out:

- **Whether the stencil effects draw at all in a client, and in a
  headset.** Set a zone down on a floor with furniture on it and look for
  the dashes on the furniture; then stand in it. If there is only the
  ring and the arches, the volumes are not drawing.
- **That things arrive where they were put.** Set a zone down at
  something recognisable, with a friend watching and another joining
  afterwards. This rests on everything world-sync's bus rests on.
- **That a raycast's result is in place before constraints read it.** If
  not, what you aim trails your hand by a frame.
- **The dice.** Roll 2d20 with a friend watching: that their board shows
  your numbers, and that the numbers vary. It rests on a parameter driver
  drawing whole numbers at random between two ends, both included.
- **The pause.** Stand inside with a friend outside: only the one inside
  should have the card and the dark, the dark should come on over a
  second and a half, the card should be gone after ten seconds, and the
  game master should stay lit. The friend outside should see the "paused"
  sign over the ring, facing them wherever they walk. Then make it large
  (thirty metres) and check from both ends of it.
- **Block obnoxious effects.** With friends at 5, 20 and 30 metres and
  someone running a loud particle effect and a screen-space shader: the
  two nearer should see the effects covered and the world dark and grey,
  fading in over a second and a half; the one at 30 m should see nothing
  change, and you should see it yourself. Everyone near should lose
  their colour, the ones in lilToon with stencils on their materials
  included: that is what the cover's sorting order and its having no
  stencil test are for, and whether a client keeps an avatar renderer's
  sorting order has only been reasoned, not seen (the built avatar has
  it; `SortProbe.Built` lists it). Then pause with it on: inside
  the ring, the world beyond should stay dark and "paused" readable,
  and a roleplay card shown then should be readable too; if they are
  covered, the client is ignoring sorting orders. Check it in a headset (both eyes covered, no edge at the side
  of the view), in front of a mirror (the reflection covered too), while
  you are invisible, and with a viewer who has your shaders blocked (they
  see nothing change). Flick it off and on quickly: nothing should jump.
- **The button.** Aim a zone and press the button over your wrist with
  the other hand: that it is where a hand finds it, that a press is felt
  (the sound and the white), and that turning the pointing hand over
  turns the mark. This rests on a contact receiver reading another
  sender's position in its own turned axes. Then set the door down
  turned: its arrow should point the way the mark's did.
- **At a desk.** Wear it on desktop: aim a zone and look about, and the
  hologram should ride where you look; "Set down" should leave it. Aim
  the door, turn "Turn it" and watch the mark's arrow go round from
  pointing at you. Switch the laser on with a friend watching: they
  should see the beam leave from your head, not from the hand hanging at
  your side. That rests on VRChat telling every copy of an avatar its
  wearer's `VRMode`, which its documentation says it does and nothing
  here has seen. Then, in VR, that the laser still leaves from the
  fingertip exactly as it did: the ray is now held there by two
  constraints where it was one and its parent's turn.
- **The portal.** That a station whose arrival point is far from its
  collider takes a traveller there, as the catch-up portal of
  avatar-stations also assumes, that they face the pad's arrow, and that
  they are let go within two seconds of arriving.
- **The key.** Hold it to something with a receiver for a trait (the
  campfire of net.wirenook.contacts takes Fire). That a contact on an
  object switched on by animation starts to send is how the contact
  tester of that package works too, and is as untried.
- **Where the light sits.** It is put on the last joint of the index
  finger, since rigs do not agree where a fingertip is. How that looks on
  a hand, and whether the beam leaves from the right place, wants looking
  at.

## Limits and unknowns

- Not yet run in the VRChat client. The notice shader has only been
  checked in the Unity editor, not in a headset.
- The real light, its placing and the reworked notice fades have only been
  checked in the Unity editor.
- The ping and the beacon have only been checked in the Unity editor: that
  they build, and where the beacon's shader puts the pin and the arrow from
  a set of camera positions. How far apart viewers' markers land, and how
  the arrow sits in a headset, are untried.
- Whether the client caps a mesh's bounds on avatars has not been checked.
  If it does, the beacon's arrow only shows while the avatar is near the
  edge of view.
- The laser's 35 degrees was not measured against VRChat's menu laser,
  which needs a headset: turn the dial until the two agree and tell us the
  number. The megaphone's quarter turn was checked in the editor on a hand
  held as a controller holds it, not in a client.
- The tools do not pose your fingers around them.

## Rebuilding the generated assets

Everything under `Generated/` and `Prefabs/` is written by
`Tools > Wirenook > Adventure Tools > Rebuild`
(`Wirenook.AdventureTools.Editor.AdventureToolsBuild.Rebuild`). The
invisible switch and presence are `Editor/PresenceBuild.cs`, which that
calls; `Rebuild Presence` in the same menu does them alone. The game
master's kit and the roleplay notices are `Editor/GameMasterBuild.cs`,
likewise called, with `Rebuild Game Master` to do them alone. The models
come from `blender/` (see `blender/README.md`); the kit has none, its
shapes are made in code.

Three tools write what the generators read:

```bash
python tools/notice_atlas.py     # every set of cards: notices, roleplay notices, the pause's card
python tools/stage_palette.py    # which swatches of the wirenook palette follow the signature colour
```

and the kit's sounds (`dice`, `pause`, `resume`) and menu icons are in
`net.wirenook.assets`, made by its `tools/sfx.py` and `tools/icons.py`.

The presence diagram (`Documentation~/presence-diagram.svg` and `.png`) is
drawn by `python tools/presence_diagram.py`, from the menu's icons and the
palette in `../wirenook-assets` and a copy of `PresenceModel`'s rule; it
needs Inkscape for the PNG. Change the rule, change the copy.

## Development

Requires Unity 2022.3.22f1 (see `ProjectSettings/ProjectVersion.txt`) via a VPM
client (prefer [ALCOM](https://vrc-get.anatawa12.com/en/alcom/)), and the
[.NET SDK](https://dotnet.microsoft.com/download) 11 for the headless checks.

The Unity project at the repository root is the development harness. It
takes `net.wirenook.assets` from a checkout of
[wirenook-assets](https://github.com/CassidyPrather/wirenook-assets) beside
this one (`../wirenook-assets`). The simplest way to get that layout is to
work in [cass-avatar](https://github.com/CassidyPrather/cass-avatar), which
mounts this repository and its siblings as submodules under `modules/`.

```bash
scripts/check-meta.sh          # every visible file has a committed .meta
scripts/check-manifests.py     # package.json sanity across Packages/
scripts/format.sh --check      # dotnet-format over the CI-visible C#
scripts/test.sh                # headless NUnit run of Runtime/Core + Tests
scripts/build-packages.sh      # VPM .zip + .unitypackage per package -> dist/
```

Pre-commit hook and git filters: `scripts/setup-git.sh`

Release: bump `version` in the package's `package.json`, commit and push,
then push a tag named for that version (`v` and the number). CI makes the GitHub release and attaches the `.zip`
and `.unitypackage`; the listing at
[CassidyPrather/vpm](https://github.com/CassidyPrather/vpm) picks them up
once this repository is in its `githubRepos`.

## Legal

Copyright 2026 Cassidy Prather <cassidy@wirenook.net>

Everything in this repository henceforth is licensed under
[AGPLv3](https://www.gnu.org/licenses/agpl-3.0.html) (See `LICENSE`) unless
otherwise specified.

As a special exception, the copyright holders give permission to link this
Program with the VRChat SDK and with Unity Technologies' proprietary engine
components, and to convey the resulting work under terms of your choice,
provided that you also convey the Corresponding Source of this Program under
the terms of the GNU Affero General Public License version 3 in all other
respects. (This exception also in `LICENSE_ADDENDUM`.)

## Credits

Descended from https://github.com/vrchat-community/template-package
([VRCHAT DISTRO LICENSE FILE](https://github.com/vrchat-community/template-package/blob/d9cf13fe9f56867cbf7315a4dbbf1901bc1537ec/Packages/com.vrchat.core.bootstrap/License.md))

Third-party material is inventoried in [CREDITS.md](CREDITS.md).
