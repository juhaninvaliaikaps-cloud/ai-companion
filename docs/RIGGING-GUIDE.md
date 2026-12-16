# Happi 2D rigging guide · JUH-316

Written by ChatGPT/Codex during JUH-316 and copied from `E:\qa\juh316\RIGGING-GUIDE.md` on 2026-12-15. Relative links point to local QA files on Jussi's PC that are not in this repo. The runtime is PSD2Live `.p2lrt` (Cubism is not used).

Read this before making another pose. Update it after each visual review. Keep the references and rejected builds intact.

## Current handover · 14 December 2026

[JUH-316](https://linear.app/juhani-mustola/issue/JUH-316/prototype-full-body-happi-with-independent-outfit-and-hair-swaps) is **In Progress**. Start with [the current walking prototype](neck-turn/Happi-Body.html). The older entries below record earlier reviews and experiments. Jussi approved [the bare face through both profiles](face-arc/Happi-Face.html). The revised neck and rear turn still need his visual review.

| Check | What to look for |
| --- | --- |
| [Neutral and early turn](neck-turn/Comparison.png) | The lower row is current. Check the shadow below the chin and the outer neck edges at 0°, 30° and 50°. |
| [Both directions in sync](neck-turn/Neck-Turn.mp4) | The left view hides the hair. The right view shows the same movement with long hair. Watch the shoulder near 115° and the ear and jaw from 145° to 170°. |
| Interactive turn and walk | Choose **Review turn**, **Include back**, then **Pause**. Step with the arrow keys and toggle **Long hair** at the same angle. Return to **Full body**, drag a hand, reverse direction and press **G** to check the glance. |

If more polish is needed, start with the softer rear ear and jaw drawings. Preserve the approved face, original skin tone and separate hair layers. Recheck the neck with hair hidden before adjusting any strands. The browser checks passed on 14 December. This local work has no branch or PR. [Wardrobe PR #307](https://github.com/juhaninvaliaikaps-cloud/ai-companion/pull/307) is separate. Unity integration and in-engine verification remain open.

## Neck and rear turns · 14 December 2026

[Revised interactive study](neck-turn/Happi-Body.html) · [Bare head](neck-turn/Happi-Bare.html) · [Synchronized turn](neck-turn/Neck-Turn.mp4) · [Before on top and revision below](neck-turn/Comparison.png)

Jussi saw the join in neutral and during rotation. Use neck-turn for this pass. Keep body-turn intact as the previous version. The approved face-arc artwork is unchanged. Review turn includes a new Include back control. Pause and step by one degree with the arrow keys.

* The underlying guide neck originally carried a second hard-edged shadow. Join the skull to the live shoulder contour using one surface. In join.js read the color inside the neck, keep the strap intact, and overlap the two opaque surfaces before fading the top layer. Sampling from shoulder edges brought the blue straps up into the skin. Use premultiplied samples near transparency. Preserve the jaw line when softening the neutral shadow.
* build.cjs registers the upper torso by the midpoint of each row. Let the usual torso landmark take over below the shoulders. Using the torso landmark all the way up stretched two pixels of the profile guide across the neck near the transition between body guides 6 and 7.
* rear.js aligns the skull, ear, chin and nape at 90°, 118°, 144° and 180°. Avoid instant changes at 104°, 130° and 158°. In hair.js let the rear lock move in front of the ear with a moving edge. Uniformly fading the whole layer made her face visible through her hair. The original rear source drawings remain lower resolution. Check ear and jaw detail with hair off, especially from 145° through 170°.
* In neck-turn, node build.cjs --bare and node build.cjs produce the standalone studies. Run node isolate.cjs for face and hairstyle independence, node neck-check.cjs for the center of the neck and frame differences, and node neck-check.cjs baseline to measure the previous study. Sample skin above the back tie, accounting for its higher position in rear views. Compare the rendered clips for side contours and motion. node study-check.cjs covers both rear endpoints. node head-check.cjs and node verify.cjs exercise the existing walking and grabbing controls. node video.cjs records the same turn with both layer settings.

* Local checks passed on 14 December. The face render matched face-arc at 13 sampled angles. Hiding hair matched 15 bare renders. The largest one-degree change in the rear scan dropped from 31.06 to 2.64 in the combined opacity and red-channel difference measure. The center strip had a minimum opacity of 254/255. The local skin brightness step reached 7.23 versus 6.23 previously, so judge the shadow shape from Comparison.png and the clip. This metric alone cannot establish that the seam is gone.

## Mounted face and separate long hair · 14 December 2026

[Interactive full body](body-turn/Happi-Body.html) · [Bare fit](body-turn/Happi-Bare.html) · [Split-screen turn and walk](body-turn/Happi-Body.mp4) · [Hair comparison](body-turn/Hair-Turn.png)

Jussi approved the corrected bare turn first. Keep face-arc/turn.js and middle.js, including the 47° and 54° drawings, and body-turn/mount.js fixed while iterating on hair. The original turn covers ±90°. The existing back guides beyond 103° are provisional. Treat those angles as a separate review.

* In body-turn run node build.cjs --bare to reproduce the fitted bare head. Run node build.cjs for the interactive version. Both embed their artwork and the same face and neck fit. Review turn allows pause and stepping. Toggle Long hair without resetting the pose. Use G or Look at me during a walk and reverse direction to inspect delayed motion.
* Keep the original P08 front and back hair for neutral. Long-Turn.png and Long-Rear.png supply independent hair drawings. Register each drawing to its own scalp, temples and part before blending in premultiplied alpha. Equal sheet dimensions can still have different margins. Blending unregistered drawings doubled the crown outline and stretched the fringe.
* Put the far lock behind the cheek as the nose turns. Route the lower hair behind the nape, preserve the tapered strand by the ear, and check both profiles. A broad vertical fade painted a dark band across the neck. A thin mask disconnected a tip from the main strand. Keep the roots fixed and let the fringe settle quickly. Existing HeadMotion chains move the back, shoulder and fine strands with separate delays.
* node isolate.cjs compares unoccluded face pixels at 13 angles with face-arc and 15 hair-off upper body renders with the saved bare fit. Both comparisons passed. node hair-regression.cjs checks both layers at 25 angles against nape-baseline.json. Review new images before explicitly recording a replacement baseline. node head-check.cjs, node study-check.cjs and node verify.cjs exercise dragging, walking, reversing, looking over, sweeping and resetting. node video.cjs captures a fixed 60 fps timeline. Interactive playback speed depends on the computer.

## Bare face correction around 42°–57° · 14 December 2026

[Revised face](face-arc/Happi-Face.html) · [Synchronized previous and revised clip](face-arc/Happi-40-60.mp4). Jussi liked the rest of the bare turn. Review this range before any hair work. Select 40°–60° to loop it. For the other direction drag left before selecting the loop.

* Keep face-first unchanged. In face-arc, middle.js registers the two internal drawings at 47° and 54° against the 40° and 60° endpoints. Track the bridge and tip separately as the nose passes in front of the far cheek. Match the brow, far eye, jaw and throat paths across the entire interval to avoid the head expanding for a single drawing. turn.js uses the exposed cheek from 40° behind the moving contour. An antialiased edge can become a translucent line when the face moves behind it.
* Run node build.cjs, node regression.cjs, node check.cjs, node arc-check.cjs revised and node compare-video.cjs. The regression checks both directions, five contour tracks, and cheek coverage. All 143 integer samples outside the open interval matched face-first exactly, including both endpoints. These checks cover contour stability. Judge likeness and far lashes by watching the clip. Source drawings and the neutral skin calibration are unchanged.

## Face before hair · 14 December 2026

[Compare the bare face](face-first/Happi-Face.html) · [Small turn then both profiles](face-first/Happi-Face.mp4) · [Angles](face-first/Happi-Angles.png). Waiting for Jussi to review identity. This supersedes the combined portrait approach below for the next turn study.

* Jussi saw an immediate change of face, complexion and hair color starting from neutral. Do not retain the old combined ±28° sequence as a supposedly fixed baseline. The former portrait renderer borrowed visible skin and features from the hair drawing. A stable crown cannot prevent this shift.
* Start with front-review/Happi-Bare-Front.png. At zero show the actual reference. Use the same bare face as the sole identity reference throughout. In face-first, Bare-Turn and Bare-Bridge provide nine selected nonzero painted views. Mirror them for the other direction while preserving the original at zero. The two sides therefore share lighting and anatomy in reverse. This is a review choice. Avoid mirroring the future hair part or its highlights.
* In turn.js register each eye, ear, nose, lips and chin. Treat the neck and jaw edges separately. Align small features before interpolating, and apply the neutral skin samples to lit skin while preserving dark linework. Review at ±15° first and check the far eye as it closes behind the nose. Keep expression, blush and blink off during this comparison.
* After face approval, use the same poses to build separate rear, side and fringe drawings. Keep hair color and the part tied to the approved front. Turning hair off must reproduce the reviewed bare frame at every angle. Never substitute facial pixels from hair art. Preserve the walking scene until assembled poses are reviewed.
* In face-first run node build.cjs, node check.cjs, node inspect.cjs and node video.cjs. The check sampled 181 integer angles, verified an exact return to neutral, and exercised pointer drag, keys, small sweep, pause and mobile layout. The fixed forehead patch varied by less than 0.5 RGB units per channel through ±15°. This measures local color only. The far lashes and ear at intermediate angles still warrant a visual check. Local HTML prototype only.

## Head turns from front to profile · 14 December 2026

[Profile review](profile-pass/Happi-Profile.html) · [8 second clip](profile-pass/Happi-Profile.mp4) · [Left](profile-pass/left-review.png) · [Right](profile-pass/right-review.png). Keep together as a baseline. Click Review turn, pause, then drag or use the arrow keys on the slider. Full body returns to the walking scene.

* Preserve the 17 frontal-turns keys through 28 degrees. Jussi spotted a different face even with a steady crown. Compare iris, lids, nose, jaw, ear, part and rim light in both directions. Use one painted face per pose. Register those features in arc.js. Keep the approved fringe patch within the silhouette and carry the long locks and their dynamics between poses.
* The left turn uses ThreeQuarter cells 2–5 and all of LastSix, numbered from zero. The right uses all six RightQuarter and all six RightProfile drawings. Mirroring the left keys flipped the part at 31 degrees and the lighting at 71 degrees. Profile.png supplies rear hair only. Pivot.png still serves the back turn beyond 100 degrees. The larger angles still need separate clean scalp and hair art for hairstyle swaps.
* Each sheet is 1536 by 1024 with six 512 square cells. Measure scale per sheet. RightProfile needs .347 instead of .266. Keep missing eye coordinates at zero even when converting right-facing points. Check the nose, lips and chin silhouette for strands that stick out below the jaw. Keep output names distinct from source names even on case-insensitive drives.
* In profile-pass run node build.cjs, node compare.cjs, node head-check.cjs, node study-check.cjs and node video.cjs. Run node face-check.cjs -1 left-review.png and node face-check.cjs 1 right-review.png. Append 0 for shut eyes and change the output filename. Inspect the 31, 46, 54 and 71 degree transitions at actual speed and a degree at a time. Pixel deltas detect abrupt changes but cannot judge likeness. Recheck the walk with head drags, grip and reversal before any Unity work.
* Verified desktop and narrow-screen review controls, both profiles, grip, reversal and hair recovery. The crown stayed between rows 17 and 19 in 121 sampled views. The largest remaining drawing change is around 71 degrees left. The build now replaces the finished HTML in one step so a reviewer cannot load half the artwork during export.

## Head, hair and hand-led walking together · 13 December 2026

[Interactive scene](together/Happi-Together.html) · [60 fps clip](together/Happi-Together.mp4) · [Pose check](together/heads.png). Local motion review only. Preserve frontal-turns as an earlier reference.

* Drag a hand outward from Front, press G while holding it, reverse, then release. Walk left or right frees the pointer for head drags. Look at me triggers a glance. HeadMotion follows the body with independent yaw and recovery. Let Happi look ahead between glances. Retain the grip, walk cycle, body springs and foot contacts throughout.
* Remove the temporary heads from the 13 torso keys. Register from the upper neck, crown and chin. Keep a single face visible at each angle. Two faces blended together produced a double iris and a second mouth at the halfway point. Use the reviewed frontal-turns portrait, fringe, eyelids and 17 poses to 28 degrees. Pivot.png supplies the wider angles, based on Happi-Source.png and the approved side and back. The right profile mirrors the left. The wider turns are a visual prototype with hair and face sharing a source sheet. Their longer lengths are split at runtime. Separate clean wide-angle face and hair artwork is still needed for a fully swappable hairstyle.
* Run the three chains of five damped links at 120 Hz in world space. Angular speed, actual travel and vertical shoulder velocity drive them. Pin the crown. The ends trail, fan and lift on sudden turns before settling. Keep the back lengths behind the torso during a glance. Mirror using the body direction even when the head switches into the front drawing range. Draw each completed hair layer as a single surface to prevent a horizontal seam on tilt.
* Keep the upper arm opaque during pivots. Interpolate the shoulder masks before compositing. Some painted interior pixels have alpha 253. Checking for exactly 255 leaves a round shoulder patch under the arm. Feather the upper arm into the underlying shading, reduce the far shoulder protrusion and retain the outside contour.
* In together run node build.cjs then node head-check.cjs, node verify.cjs, node gait-check.cjs, node stress.cjs, node touch-check.cjs, node isolation.cjs and node locality.cjs. For visual QA use heads.cjs, mid.cjs, run.cjs and video.cjs. Check fast reversals, blink, full shoulder reach, the 28–40 degree change and hair length on both sides. A one-pixel crown range over 121 samples checks registration only. Review identity, movement and the visible drawing changes with Jussi before integration.

(18+ section kept local only, not in the public repo.)

(18+ section kept local only, not in the public repo.)

## Hip weight, secondary motion and push-off · 13 December 2026

[Interactive stride](walk-sway/Happi-Stride.html) · [Full speed](walk-sway/Happi-Stride.mp4) · [Matched physics comparison](walk-sway/Physics.mp4) · [Ankle at quarter speed](walk-sway/Push-Off.mp4)

Jussi liked the first profile walk but wanted a more feminine hip sway, visible secondary physics and a step driven by the calf and ankle. Keep her athletic pace, relaxed arm and confident posture. The profile preview in walk-study remains intact. This revision is awaiting Jussi's review.

* Walk in walk-sway/hand.js rotates the pelvis forward and lets the unsupported hip drop with a different timing. Solve each knee relative to its own raised or lowered hip. Keep the upper body steady with counterrotation. At the sampled pace, near hip travel goes from 23 to 33 rig pixels peak to peak.
* Secondary motion was active previously. The rear vertical response was only about 2 pixels after weighting at the sampled pace. Drive each spring from the motion of its own attachment, including foot loading and hip drop. Use distinct responses for the chest, hips, thighs and seat. Carry the suit with the same skin weights. The live preview starts at 100% and allows 50–140%. The zero strength view only exists in the comparison clip, using the same pose and timing.
* One rigid rotation around the toe made the foot look stiff. Keep the heel, ball and toe pad distinct. The heel rises late in stance and the toe pad stays anchored for the first 14.5% of the following step. Transfer the load into the next heel, let the toes uncurl and clear the floor, then lift them slightly for the next heel strike. Use the calf response before and through push-off. Keep contact shadows under the loaded part of the sole. The foot uses the existing side art on articulated geometry. Toes flex as a group.
* Run node build.cjs, node measure.cjs, node gait-check.cjs, node check.cjs, node foot.cjs, node stress.cjs, node render-check.cjs and node verify.cjs in walk-sway. Test results covered 424 steps, 26,584 sampled support contacts, segment lengths, toe anchor, both directions, release, re-grab and narrow viewport. At 140% there were no inverted painted triangles across the 739 moving samples in the stress run. Use video.cjs, comparison.cjs and ankle-video.cjs to reproduce the clips. The interactive test remains local and independent of Unity.

## Walking together in profile · 13 December 2026

[Interactive walk](walk-study/Happi-Walk.html) · [Direction change at 60 fps](walk-study/Happi-Walk.mp4) · [One gait cycle](walk-study/walk.png)

Jussi wants an athletic, confident stride with a little hip sway and the face looking ahead. The walk is a separate local study awaiting visual review. Preserve the approved single step in step-study. Keep hair independent and all eight secondary motion channels active, including during turns and recovery.

* Drag either hand to lead left or right. Pull farther for a brisker pace. Finish placing the feet before reversing. Face the direction of travel in full profile before advancing. Return to front once stopped. Walk left and Walk right play the same controller with a moving hand target. Stop or release to come to rest.
* Walk in walk-study/hand.js tracks foot contacts in world coordinates. Drive the camera and floor from actual travel. Heel strike, full sole contact, toe push-off, swing and the closing step have different timing. Solve thigh and shin lengths from the hip to the rotated ankle. Ease the pelvis through its lower height bound to avoid the knee popping straight. The stride travels 238 drawing pixels per full step at 0.465–0.59 seconds. Shorten the first and closing steps.
* Aim for a steady upper body. Roll the pelvis toward the supporting side as the other knee comes through. The near hip moves forward with its leg and the shoulder counters it. Keep the elbow relaxed and flexed throughout the free arm swing. Lower the hand on a reversal to limit shoulder extension. The reach marker separates from the palm when the target is beyond comfortable reach.
* Use the hairless left profile from hand-study/Turn.png, mirrored for right travel. draw.js uses an articulated leg mesh per side. The farther leg uses the same profile with softer contrast and a rounded upper edge hidden under the pelvis. A rectangular crop left a visible notch. End the torso layer above the waistband to keep a second garment edge from appearing during the hip swing. The art still shares one foot drawing between heel and toe poses. Dedicated sole and toe drawings and independent gaze are future refinements.
* Run node build.cjs, node gait-check.cjs, node check.cjs, node render-check.cjs, node verify.cjs and node video.cjs in walk-study. The gait checks covered 424 steps, both hands and both directions, 26,584 sampled support contacts, fixed segment lengths, directional travel, release and recovery. Browser checks cover hand capture, reversals, re-grab, automatic walking, narrow viewport, focus loss and reset. Confirm waist placement and stride feel in motion. The browser test is independent of Unity and PSD2Live.

## First hand-led step · 13 December 2026

[Interactive step](step-study/Happi-Step.html) · [Three pulls at 60 fps](step-study/Happi-Step.mp4) · [Step phases](step-study/steps.png)

Jussi reviewed the first step and said it looks very good. Keep it as the single-step baseline. The previous hand-study preview is intact. Use its hairless body and arm drawings in the new build. Keep all eight Follower channels alive through loading, landing and recovery. No new generated images or Unity changes in this pass.

* Pull down beyond the resting hand for a step toward the viewer. Pull outward for a side step. Pull across her waist and past the opposite edge of her reach to finish the turn before stepping. The three buttons play the same input paths through Reach. Reset restores the start position. The forward approach uses 7.6% perspective enlargement and changes the ground position by 28 pixels. One forward approach per reset. Sideways travel is bounded by the stage.
* CatchStep in step-study/hand.js requires sustained overreach for 100 ms after the pivot. Latch one step per grip. Keep tracking the hand in world coordinates while the root moves. Do not lengthen the arm. Release before commitment cancels the pull. After commitment, finish placing both feet even if the grip opens. Return to neutral where she landed.
* The lead foot lands at 426 ms. Transfer weight before the trailing foot leaves at 442 ms and settles at 752 ms. Complete the recovery at 920 ms. Both feet have their own projected knee, ankle, toe rotation, contact shadow and world anchor. Account for perspective at the planted foot. In draw.js, render the whole pose to a single surface before display scaling. Two separately scaled surfaces left a visible line across the upper legs. Avoid an exaggerated sideways waist bend while the supporting foot is loaded.
* Rebuild with node build.cjs in step-study. Ran node rig-check.cjs, node step-check.cjs, node check.cjs, node verify.cjs and node video.cjs. Passed 30 landing scenarios with fixed support anchors and no repeated steps while held. Browser checks cover both hands, all three pulls, opposite re-grab, focus loss, reset and a narrow viewport. Review the forward knee lift, landing timing and quick rear pivot by eye. Current feet use the existing standing art with articulated legs. Dedicated foot contact and push-off drawings should be reviewed before continuous walking. No walking cycle yet.

## Default body motion and hand interaction · 13 December 2026

**Jussi's standing direction** — every body movement carries secondary motion. Run it during idle breathing, hand drags, turns, holds, release, recovery and future steps and walking. The comparison switch in the older study is for QA only. Keep the hair off the body art so hairstyle motion can be added independently. Keep blush separate.

[Drag either hand](hand-study/Happi-Hand.html) · [Watch both directions](hand-study/Happi-Hand.mp4) · [Source art and prompts](hand-study/ART.md)

* Use the shared Follower from body-motion/motion.js. Step at 120 Hz, keeping spring state across angle changes and release. Feed actual chest and pelvis motion, including lift, roll and turn. Use independent horizontal and vertical pairs for chest, hips, thighs and seat. Fade between front, profile and rear weights as the body turns. Keep swimsuit edges attached. Let stillness settle the response instead of looping a bounce.
* In hand-study/hand.js, Reach owns the hold and release. Solve from shoulder to palm with fixed segment lengths and projected depth. Use a bent elbow even at full extension. Let the elbow rotate toward the outside on close reaches. Slow the wrist orientation when viewed end-on. Match the grip center across open and closed hands. Keep one thumb orientation through profile. Move the free arm with the hip when the torso leans away.
* Use the original front face and body at rest. The 12 other hairless body drawings include head angles as temporary guides. draw.js aligns the contours and uses the nearer drawing for fine details. Mirror the turn for the opposite hand, preserving the original front at rest. The profile and feet can still change in visible steps. For independent head and gaze replace the guide heads with registered neck and head layers before adding hair. Check the neck, both shoulders and wrist at full height.
* The current limit shows the distance to the pointer while she pivots in place. Review both sides with Jussi before adding the step. The next phase should use sustained excess pull to shift her weight and move one foot. Keep the hand attached and carry spring state through foot contact. Walking together follows separately.
* In hand-study run node build.cjs, node rig-check.cjs, node check.cjs, node verify.cjs and node video.cjs. Review high, low, folded, profile and back poses, quick reversals, release while turned and loss of focus. This is a standalone browser prototype. The Unity rig still needs its own integration and checks.

## Front-view motion baseline and faster smile · 13 December 2026

[Compare the movement](body-motion/Happi-Movement.html) · [Six seconds at 60 fps](body-motion/Happi-Movement.mp4) · [Faster smile](happy-study/motion/Happi-Smile-Quick.html). Jussi reviewed the front-view movement and said “It looks very good.” Use this design as the visual baseline for the next front-facing animation. Keep the smile at 360 ms into Happy and 490 ms back to Neutral. The prior timing is preserved in Happi-Smile-Slow.html and its clip.

The test uses the clean hair-fit/layers/Body.png with the established 416 × 1512 anchor layout. Old art in the anchor bundle includes hair traces. Use the clean body for the visible skin. In body-motion, motion.js drives a weight transfer, counterrotation and a small dip with planted feet. A fixed 120 Hz spring simulation takes acceleration from the chest and pelvis. Separate responses act on the chest, outer hips and thighs. Keep their attachment points stable, carry fitted fabric with the body and reduce movement on the loaded leg. The slider scales only these offsets. Arm movement is shared across both panels.

Use the dip at 4.5–5.3 s for the clearest comparison. render.js draws a weighted triangle mesh in software. build.cjs uses 21 sampled frames from the smile. The standalone preview retains all 61. The head remains hairless and the blush is off. A true rear view needs a registered rear body with its own weights. Strong bends, crossed limbs, and clothing that uncovers skin require extra art at those poses. Avoid reusing the front weights for the rear. This experiment uses a single fitted outfit and a fixed six-second move. It does not implement outfit changes or the shared runtime.

Build with node build.cjs, then use node physics-check.cjs, node verify.cjs, node check.cjs and node video.cjs. Check knee shapes, shoulder seams, feet and the neckline in motion. Use the clip for judging speed if two software views play slowly. Compare future runtime captures against this local preview.

### How to reproduce the reviewed motion

* Start with the weight shift. Keep both feet planted, bend the knees on the dip and let the shoulders counter the pelvis. Check the arms, head and neckline with secondary motion off before tuning the softer areas.
* Drive each response from changes in velocity of its own attachment. Use the fixed 120 Hz step and the damped follower in [motion.js](body-motion/motion.js). A sustained pose should settle. A change of direction should produce a short delay and a smaller rebound. Avoid adding a repeating bounce at rest.
* Keep the garment attached to the same moving surface. Fade displacement near joints and the centerline. Reduce motion on the leg carrying the weight. Tune the upper body, hips and thighs separately. Use the controls below as the starting point. The 100% setting is the preview default. Jussi did not specify a custom slider value.

| Region | Drives the movement | Horizontal / vertical frequency (Hz) | Horizontal / vertical damping ratio | Horizontal / vertical limit (native px) |
| --- | --- | --- | --- | --- |
| Chest | Ribcage and shoulder lift | 2.42 / 2.50 | 0.37 / 0.37 | 8 / 13 |
| Outer hips | Pelvis shift and drop | 2.92 / 3.12 | 0.47 / 0.46 | 7 / 7 |
| Thighs | Pelvis motion and weight distribution | 3.36 / 3.72 | 0.51 / 0.50 | 5 / 5 |

### Before carrying this into another animation

1. Compare the same action at 0% and 100%. At zero, both panels must match. At 150%, check for inverted triangles, pinched knees, strap drift and foot sliding. The limits above apply to each follower before regional weighting and the strength control.
2. Keep the expression, blush and hair controls independent of the body springs. Play the faster smile with blush off first. When adding hair, keep the roots on the skull, move the long ends after the shoulders, and render bangs above the eyelids. Check a blink during the dip.
3. Treat the six-second loop as a comparison scene. A live implementation must take input from the current animation and retain spring state between motions. On a discontinuous pose change, reset positions and velocities to the new anchors to prevent a false kick.
4. Review the rear and side separately using registered artwork and their own weights. The front test only shows the outer hip contour. Verify larger movements and outfit changes separately. Unity and PSD2Live integration remain open.

## First animation · Neutral to Happy · 13 December 2026

[Interactive smile](happy-study/motion/Happi-Smile-Live.html) · [3.4 second clip](happy-study/motion/Happi-Smile.mp4) · [Blush off above, full strength below](happy-study/motion/Blush-Check.png). Jussi accepted the Happy expression artwork. The front-view test uses the faster smile. The blush stays independently adjustable and defaults to off. No hair, speech, blink or yaw on this study. No Unity or native rig export.

* Play or press Space to loop. Pause and scrub the smile in either direction. Check the first opening around 30 percent and hold both endpoints. Quarter speed shows the chin, brow and ear contours clearly.
* The four source drawings supply 61 positions. Smile.png supplies the curved closed smile, then Parted.png supplies the opening mouth and upper teeth. Use their local lip landmarks only. Both drawings have different dimensions from the originals. In expression.js separate the mouth aperture from jaw travel, cheek lift and brow response. Align the skull vertically at the crown and horizontally on the sides. Ease the handoff so the contour never steps. Align the ear lobes independently from the jaw. Map the inked chin edge before sampling face color. Leave the neck base steady.
* Use [Happy-Base.png](happy-study/motion/layers/Happy-Base.png) for the unflushed expression. Keep [Blush.png](happy-study/motion/layers/Blush.png) as a separate transparent texture at the same 1111 × 1415 size. Default the blush control to zero. Follow the cheeks through pitch with a small inset at neutral. Clip to the skin with source-atop and apply before any front hair. Never animate intensity automatically with the expression. Preserve the original neutral skin warmth. The clean color study supplies only a palette. Keep the approved eyes, jaw and mouth.
* A common alpha value inside the painted face is 253. Treating every value below 255 as an outer edge can erase the mouth detail or darken teeth. Check actual color in the lip opening and make sure turning blush off restores the unmodified frame.
* From happy-study/motion run node layers.cjs, node build.cjs, node export.cjs, node live.cjs, and node blush-check.cjs in order. The first HTML file is a working render. Share Happi-Smile-Live.html with cached frames. Run node check.cjs for sample frames. The checks cover the source hashes, central opacity, loop, speed, all scrub positions, separate tint, edge alpha, and restoration at zero. Inspect the brow tail and fine lashes at half strength manually. The browser preview is for motion review only.

## Current identity and expression keys · 13 December 2026

Jussi chose [Happy](happy-study/approved/Happi-Happy-Front.png) after the brighter eyes pass. It is the first reference's joyful smile with a slight backward nod. Keep [Neutral](front-review/Happi-Bare-Front.png) as the default. Jussi asked to see the expression without hair first. [Reference comparison](happy-study/Happi-Smile.html) includes earlier candidates for context. Do not select one of them by filename similarity. The chosen Happy SHA-256 is B481EADF54DAF14DD05E6D2C06B8D1BFC602376E14A8F5AB5637139507E5CB19.

### What carries the smile

* Keep the neck planted. The cheeks rise, the lower lids respond, and the mouth corners lift before the jaw opens. The gaze stays with the viewer. Keep the amber detail and a single catchlight. Use the approved facial landmarks to judge the slight chin lift. If the eye centers are above the ears and the nostrils dominate, the head tipped too far back.
* Preserve her head width, parting line, jaw outline, and ear height across drawings. Check scale at the skull and neck before measuring eye and mouth positions. Locking the eyes to the neutral row erases the lift. The two 01_happy.png files are acting references only. The first is under portraits_arcane.
* Check the closed smile and first glimpse of teeth in both directions. Draw the inside of the mouth as it opens. The upper teeth follow the upper lip, the tongue and lower lip follow the jaw. Inspect for a second lash, two rows of teeth, shimmering, or a gap under the chin. Judge the in-between poses separately from the approved endpoint.

### Hair on subsequent passes

1. Keep portrait.js and fringe.js from frontal-turns as the current browser baseline. For a new angle, use the approved combined portraits for the silhouette and part. Build the bare face and a clean body with all shoulder hair removed. The original long lock belongs to the long style. Turning hair off must leave no trails on skin or straps.
2. Place the back length behind the neck. Seat the crown at the part and temples, compress the far side, and tuck the near lock behind the ear. Place the shoulder lock over the torso. Render expression, eyes, blink and speech on the head before drawing the fringe with its own shadows. Keep the brows, lids, ears and jaw out of the moving hair.
3. For Happy, check the expression without hair first. Later, fit the hair roots to skull pitch while keeping cheeks and brows free underneath. Redraw contact edges if they miss the new pose. Never bake Happy into the hairstyle. Check open, halfway and closed eyes at either extreme and through reversals. Keep fine translucent tips visible over lids, and compare the layered result with the approved portrait at rest.
4. Use one continuous motion clock for both views. The shoulder ends lag longest, the cheek ends move less, and the bangs settle first. Pin roots, ears and jaw. Test slow motion and fast reversals on both light and dark. Recheck the exported file, including the frame before the strongest right turn. The details below record settings, scripts and earlier mistakes.

## Bangs and face-framing strands, 13 December 2026

[Drag to turn](frontal-turns/Happi-Fringe.html) · [Voice preview](frontal-turns/Happi-Fringe.mp4) · [Open, halfway and closed](frontal-turns/Blink-Fringe.png). Awaiting Jussi's review. The previous long hair motion was approved and is preserved below.

Check the foreground alone before changing layer order. The circular eye cutouts erased hair before the eyelids were drawn. In portrait.js, traceFringe restores the temple edges and tapered locks on each of the nine drawings before interpolation. Keep the brows and lids in the face. Keep the foreground last, after gaze, blink and speech. Do not cut holes in it using eye geometry. The clean face asset stays unchanged.

In fringe.js the bangs follow the quicker section of the rear lock, and the cheek ends follow the shoulder. Cap them at 2.15 and 3.25 portrait pixels respectively. Keep the silhouette pinned near the ear and jaw, smooth the coverage around ear height, and sample the original layer every time. Return the original at rest. Do not shift the whole head or accumulate blur.

Run node build.cjs, then node fringe-check.cjs for 17 angles in both directions and three blink states. Inspect Blink-Fringe.png for thin tips, lid overlap and temple gaps. The automated overlap check covers opaque strands. Inspect translucent edges by eye. Run the existing pose, long hair, control, drag and speech checks too. follow-check.cjs now checks the pinned crown above the moving fringe. The earlier sources are in pre-fringe.

## Hair follow-through, 13 December 2026

[Interactive preview](frontal-turns/Happi-Hair-Motion.html) and [20-second clip](frontal-turns/Happi-Hair-Motion.mp4) were approved for long strand motion. The previous edge pass remains in Happi-Hair-Edges.html and pre-swing. No artwork changes.

hair-motion.js uses continuous yaw to drive two damped sections per lock. Leave the crown and face fixed to the pose. The longer shoulder lock follows a little later than the rear lengths. Update once per frame in build.cjs and show.cjs. Both views share the same state. Reset clears velocities and offsets. Keep the extra transparent side margins and sample whole native rows to avoid seams.

Run node dynamics.cjs for response timing, node follow-check.cjs for rendered tip motion, clearance and hair-off invariance, and node drag-check.cjs for held turns and reversals. Sample the first frame reaching the requested angle inside the animation loop. A later browser read may already show the settled pose. Repeat the regular pose, edge, control and voice checks. Copy tested Happi-Nine.html and .mp4 to the versioned preview names only when updating this pass.

## Hair edges, 13 December 2026

[Earlier edge preview](frontal-turns/Happi-Hair-Edges.html) preserves the previous build. [Before and after](frontal-turns/Hair-Comparison.png) shows what the old mask lost. Source portraits remain unchanged.

Jussi noticed cut strands. The old brightness thresholds removed warm highlights, and rectangle clips abruptly switched the long locks on at the sides and shoulder. Use colour contrast against the pink background, soft coverage at the fringe, and overlapping gradients on the lower locks. Interpolate transparent edges with alpha weighting. Keep the hair fade separate from the face. The blue behind the skin drawing must never be treated as opaque mouth or eye detail.

Run node hair-check.cjs against the preserved pre-edges build. Inspect edges.cjs and dark.cjs renders as well as a slow turn. Look for broken tips on the sunlit left edge, abrupt horizontal cuts, stray blue pixels at the far jaw, or skin visible through the shoulder lock. The automated checks cannot judge all these details.

## Full-body preview with the approved nine poses

Jussi approved the nine portraits in [the frontal turn viewer](frontal-turns/Happi-Frontal-Turns.html). [The new full-body preview](frontal-turns/Happi-Nine.html) and [video](frontal-turns/Happi-Nine.mp4) are awaiting review. Approval of the artwork does not cover the layer cuts, eight interpolated positions or motion.

- Use frontal-turns as the working directory. Keep viewer.html and the A, B and C sheets unchanged. The body build reads their exact order and camera placements from viewer.html. Never mix in the older wide turns.
- portrait.js separates the nine keys into rear hair, head and front hair at load time. The Under sheets provide missing skin and contours. Use the approved turn sheets for facial landmarks and visible detail. Neutral uses front-review/Happi-Bare-Front.png. Lower hair on the shoulders is carried over from P08. Keep the iris and lip cores opaque. The skin color key used to make dark irises translucent. Keep the jaw outline off the foreground hair to avoid a second chin when speaking.
- Run node build.cjs, node verify-poses.cjs, node controls.cjs and node live-check.cjs. Run node look.cjs for sample poses and node show.cjs for the video. All are local browser checks. Inspect the part, temples, neck, eyelid on the far side and the shoulder lock during speech and slow reversals. The long hairstyle and hair-off mode are included. No new native or Unity export yet.

## Frontal redraw, 12 December 2026

Jussi rejected the change in head shape and hair size when the restored front switched to the previous wide angles. Do not mix those two sets again. The earlier neutral pixel test only verified one pose.

[Review the nine positions](frontal-turns/Happi-Frontal-Turns.html). The middle drawing is the original front-review/Happi-Source.png. The other eight use new portraits from Turns-A, B and C. The first shallow left drawing from B was too frontal. Use C top left there. Jussi approved this exact nine-pose sequence. Keep it unchanged and compare all new rig exports against it.

In frontal-turns run node review.cjs and node check.cjs. Compare crown, eyes and chin against the fixed front, then check hair volume, ears, fringe, face shape and texture through a full reversal. The original has a softer finish. Keep the approved bare face for the layered rig. These new keys still need separation before animation.

## Historical identity correction · 12 December 2026

**Identity correction supersedes the earlier long-hair preview.** Jussi rejected the face introduced by redraw/Center.png. Never use that sheet as a face source. The [corrected preview](redraw/Happi-Restored.html) uses the approved bare front directly in P08 and existing hair-fit/layers heads in P05–P07 and P09–P11. Hair is separate. Preserve the six approved turn paintings outside those positions. Check the transition at ±3 to ±4 for a change in hair silhouette and shading. No approval yet for this motion.

Run node live.cjs then node identity.cjs in redraw. live.cjs checks the source SHA-256. identity.cjs checks the neutral face against a separately rendered approved portrait over 296 × 242 pixels through hair toggles. View [the comparison](redraw/Identity.png). A source checksum alone cannot catch the wrong artwork being drawn. Keep this pixel test in the release checks. Copy the tested Happi-Live.html to Happi-Restored.html for the corrected link.

- Jussi approved the [bare front](front-review/Happi-Bare-Front.png). Press Space in [front review](front-review/Happi-Front-Review.html) to compare with the original. Preserve her facial proportions and head size.
- Use the earlier [painted turns](full17/angles.png) and [full-body sequence](full17/reviewGrid.png) for the relationship between hair, ear and face. Their hair was baked in. Use them as drawing references only.
- Jussi rejected the [separate long hair fit](hair-fit/release/TurnPreview.png). The temples passed every opacity check and it still looked like a wig. Keep the build for controls and regression tests.
- [Six new drawings](redraw/Happi-Turn-Study-01.png) were approved by Jussi for the appearance of the turns on 12 December 2026. The crown touches the frame and the center turn needs more steps. Allow margin around every strand before cutting layers. The wider turn positions now use these drawings.

## Draw the turn first

1. Draw face and hair together for the visual target. Show the front, a small turn and a strong turn each way at matching scale. Check beside the older art at full size and at the size seen on the body.
2. Follow the part around the skull. Reveal the near ear progressively. Tuck hair behind it, leave a fine strand in front and shade the temple under the roots. Compress the far fringe as the face turns. Keep the long lock on the viewer's left shoulder. Never mirror the whole hairstyle.
3. Separate the approved drawing into rear hair, clean body, hairless head with expressions, then front hair and its contact shadows. Toggle styles without moving the head. Compare the recomposed pose against the drawing, especially around the ear and brow. If the silhouette differs, redraw that angle. Enlarging the cap and stretching the bangs to cover gaps failed.
4. Only then add intermediate drawings. Watch the part, ear, nose, jaw and cheek strand through slow reversals. The nose and far eye must change perspective. Sliding the head sideways, crossfading two jaws or stretching a frontal face loses the turn.

## Preserve identity and scale

Original sources live under C:/Users/Jussi/Downloads/portraits/HappiLive2D/new body pics/HappiChatGPTedits. Use Happi Neutral Face HD.png for identity and Happi Default - Front.png for hair length. Arcane portraits supply expression cues only. Retire separate/Neutral.png and older Bare.png experiments.

The approved 1111 × 1416 bare front has SHA-256 3269E9AF6C8DDF38439D5D037A042EC0B0489FB1F6FA75E9F97814F1DD0FA121. The hair-fit copy matches.

| Reference | Placement in 416 × 1512 body coordinates |
| --- | --- |
| Approved bare front | Scale 0.18 at (101.53, 18.3). Eye line about 170, lips 219, chin 246 |
| Head canvas | 640 × 648 at 0.35. Map (320, 354) to (201, 170) |
| Clean body | hair-fit/layers/Body.png, 372 × 1282 at (23, 206) |

The old 980 × 1250 portrait used 0.20. Compounding 0.57 and 0.395 made it 12.6% too large. Recheck landmarks whenever the source resolution changes. Keep the neck and camera fixed.

## Failures to catch before showing a preview

- Switch hair off. Inspect both eyes, cheeks, jaw, ears, straps and collarbones on light and dark backgrounds. Repaint exposed skin where strands were. The raw Body.png has leftover hair. body.js builds the clean plate with Shoulders.png.
- Switch short and long hair while speaking and turning. Look for clipped wisps, white edges, stray shadows and a floating crown. Check both shoulders, hands and feet in the full view.
- Preserve the painted irises, catchlights and eyelid curves. Blink fully at every turn. Let gaze relax near extremes. Move cheeks and jaw with speech and check the chin against the neck.
- Scrub every pose in both directions, especially the penultimate right turn where only eyes once remained. Hold each boundary, reverse slowly, then play at speed. Verify the actual exported file and refresh stale tabs.

## Local build and verification

Work on E: in a new version folder. Keep source sheets, renders and screenshots separately named. Check hardcoded paths in copied scripts. Follow repository AGENTS.md and read JUH-316 before starting. Notify Jussi before GPU or Editor use. Keep the private 3D experiment separate. Use PSD2Live and the .p2lrt export under the JUH-304 decision. Keep Cubism out of Unity.

The hair-fit folder is the technical baseline. face.js handles P00–P16 with P08 centered. ParamAngleX runs from -20 to 20 in 2.5 steps. ParamHair selects 0 off, 1 short and 2 long. grab.js handles browser gaze and dragging.

1. Run node bake.cjs before node pack.cjs. Run node audit.cjs, node sweep.cjs, node checkrelease.cjs and node temples.cjs. Use node TurnPreview.cjs for stills.
2. author.py and assemble.py build the editable project and anchored/Happi17.layout.p2lrt. Respect the 64-child grouping limit. Verify the exported runtime with check.py and coverage.py. Render with render.py. Confirm release copies match the tested files.
3. The rejected build passed 816 combinations of pose, eyelids, mouth and hair, plus 1,203 native yaw checks. The temple rectangle x123–279, y115–204 was fully opaque in all 17 long poses. These checks detect missing layers and gaps. Only visual review can judge attachment, likeness and motion.

## Keep learning

Append the date, Jussi's verdict, exact asset path, visible symptom, change tried, evidence and next check. Mark approval separately for stills, motion and integration. Link the update in Linear so the next session can find it.

## 12 December · Approved turn art and first breathing study

Keep redraw/Happi-Turn-Study-01.png unchanged. SHA-256 480AD7EECCD9F3070E84FD2A64D0F48CE6D524DA1C58E4CBF23A7B6DB3C74943. Approval covers these six drawings only.

- [Layer study](redraw/Layers.html) uses study.cjs, Hidden.png and the approved sheet. Toggle rear and front off together to see the base. Composite at source resolution before scaling to avoid fine gaps. Contact.png still carries original face and shoulder pixels, including facial details. Isolate those from hair before applying blinks or speech. Check the straps, ears and far cheek edges on each mask. Do not treat this as animation-ready.
- [Idle preview](redraw/Happi-Idle.html) uses the prior short style. Build with node idle.cjs from redraw and check with node verify.cjs. breath.js varies cycles between 4.35 and 4.9 seconds. Abdomen leads, then ribs and shoulders. Compare still isolates the movement. Check hand, hip and foot stability and avoid visible bands across the torso. Browser study only, pending visual review.

## 12 December · Independent face layer

Use [Turn-Layers.html](redraw/Turn-Layers.html) for the latest six-pose study. Run node split.cjs in redraw to rebuild v2/Rear.png, Base.png, Front.png and Proof.png. The viewer uses three layers plus the untouched source for comparison. The old Contact.png workaround is retired. Keep the approved original unchanged. Check each local panel in the 3 × 2 sheet with row = floor(index / 3). Compare bare, hair alone and assembled at native size. The hidden-skin drawing needed individual alignment near the ears, especially when facing right. Profile edges, shoulder locks and shadows still differ slightly. This is a static study.

Run node speech-check.cjs for the short-haired breathing preview. The full muted clip reached all 17 poses and four cycle settings while sampling blink and speech cues. This checks playback only. The six new paintings still need expression layers and intermediates before animated review.

## Historical pass · Long hair with stronger breathing before identity correction

Open [Happi Live](redraw/Happi-Live.html) or watch the [20-second clip](redraw/Happi-Live.mp4). Pending visual review. The identity correction above supersedes this face setup. It uses long hair or hair off. The older short cut remains in Happi-Idle.html.

From redraw run node split.cjs to refresh v2, then node live.cjs. The six approved painted turns plus three center keys from Center.png supply nine drawings. turned.js builds eight additional registered positions, tracks eyelids and jaw, and composites hair at source resolution. Keep a backing under the moving jaw and cut the far eyelid opening only where the underlying face is opaque. Scrub the first rightward turn and check the far lash, cheek strand and neck join at full size. The new central face and the motion have not been approved.

bodylife.js roughly doubles rib expansion and shoulder lift. The abdomen leads, shoulders follow and a slower weight shift carries the head. Compare still isolates the body. node controls.cjs tests both drag views, hair switching, pause and the lower body. node live-check.cjs tests voice playback. node show.cjs renders the movie. No native export or Unity changes.
