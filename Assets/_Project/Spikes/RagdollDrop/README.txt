JUH-311 throwaway ragdoll. Scratch scene only. It is not in the player build and it is not wired into Happi's avatar modes.

Art
The hand-sliced sauna file happi_sauna_pov_dusk_layers.psd (Git LFS, on the JUH-299 branch) is a seated side view. Its layers split one arm into upper arm, forearm and hand, plus the head, one hair mass, the towel and a single body. The thighs are fused into that body, and the shins and feet are outside the frame. There is no second arm, so those layers cannot supply the limb set this test asks for.

The pieces are cut from one other SFW picture already in the repo: Assets/_Project/Resources/HerRoom/characters/happi_idle_0.png (Her Room idle, front view, leotard and leggings). It is a small chibi, not the sauna anime cutout. Hair is two side locks. No 18+ art, and nothing from the private 3D experiment (JUH-269 to JUH-272).

How to try (Unity 6000.6.6f1)
1. Open this project.
2. Open Assets/_Project/Spikes/RagdollDrop/RagdollDrop.unity. Do not add it to the build.
3. Press Play. She starts above the floor.
4. Press the left mouse button on the hand on the right side of the screen, drag her up, and release.
5. She falls onto the floor. There is no stand-up and no switch to a live rig.

The pieces overlap a few pixels under each joint. A small bend hides the seam. A large bend shows the gap.

Physics
ProjectSettings keeps Physics 2D in Script mode, so Play does not step it. RagdollDropStage calls Physics2D.Simulate once per FixedUpdate while this scene is playing. Leave that project setting as it is. If the mode is already FixedUpdate or Update, the stage does not call Simulate, so she is not stepped twice.

This scene was not played in the editor that prepared it. Please judge the paper-doll look by eye.
