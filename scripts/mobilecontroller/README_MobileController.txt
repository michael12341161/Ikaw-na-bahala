MOBILE CONTROLLER SETUP

1. Player setup
- Add MobilePlayerController to your player.
- Add GroundDetector2D to the same player.
- Make sure the player has a Rigidbody2D.
- Do not keep another movement script enabled on the same player at the same time.
- Recommended Rigidbody2D settings:
  Body Type: Dynamic
  Gravity Scale: 3 to 5
  Freeze Rotation Z: enabled

2. Ground check setup
- Create an empty child object at the player's feet.
- Assign that child to GroundDetector2D > Ground Check Point.
- Set Ground Check Radius to about 0.15 to 0.25.
- Assign your ground layer to Ground Layers.
- Tag your floor and platforms as Ground.

3. Joystick setup
- Import Joystick Pack.
- Create a Fixed Joystick on the left side of the canvas.
- Drag the FixedJoystick script component into MobilePlayerController > Movement Joystick.
- Do not drag the Image component from the joystick object.
- On the mobile canvas, use Canvas Scaler > Scale With Screen Size with Reference Resolution 1080 x 1920 and Match 0.5.

4. Flashlight setup
- If you already use your current PlayerMovement and DarkVision style, you do not need a flashlight GameObject.
- In that setup, MobilePlayerController drives the player's Animator states like walkf, runf, idlef, and jumpf.
- Assign the player's Animator to MobilePlayerController > Player Animator.
- For movement audio like your PlayerMovement setup, assign Walk Footstep Clip, Run Footstep Clip, and Jump Sfx on MobilePlayerController.
- You can assign Footstep Source if you want a specific AudioSource, or leave it empty and the player AudioSource will be used automatically.
- MobilePlayerController now keeps the mobile button canvas above DarkVision automatically. If your buttons are under a different canvas, you can assign that canvas to Mobile Controls Canvas manually.
- You can leave Flashlight Object empty.
- If you do have a real light object, you can still assign it to MobilePlayerController > Flashlight Object.
- Use the Flashlight button OnClick to call MobilePlayerController.ToggleFlashlight.

5. Jump button
- Create a UI Button.
- In Button > On Click(), drag in the player object.
- Choose MobilePlayerController > Jump().

6. Sprint button
- Create a UI Button for sprint.
- Add an EventTrigger component to the sprint button.
- Add Pointer Down -> MobilePlayerController.StartSprint().
- Add Pointer Up -> MobilePlayerController.StopSprint().

7. Item button
- Create a UI Button.
- In Button > On Click(), drag in the player object.
- Choose MobilePlayerController > Interact() or MobilePlayerController > PickupItem().

8. Door button
- Create a UI Button.
- In Button > On Click(), drag in the player object.
- Choose MobilePlayerController > OpenDoor().

9. Door setup
- If your project already uses the existing door teleport system in Assets/scripts/Door, keep using Door + Teleportation.
- Tagging that door trigger object as Door is optional now, because MobilePlayerController can detect Door.cs directly.
- Exit doors can use the exitdoor tag so the mobile Door button can find them reliably across all floors.
- MobilePlayerController.OpenDoor() supports Door.cs directly, so no door Animator is required.
- MobilePlayerController.OpenDoor() also supports FirstDoor, SecondDoor, ThirdDoor, FourthDoor, and ExitToScape.
- If you do want a separate open/close visual, you can still use DoorInteraction with optional visuals or an Animator.

10. Item setup
- The item button supports your existing Paper, CollectFuel, CollectKeyCard, KeyCollect, and GetCode scripts directly.
- Generic pickup objects can still use the Item tag.
- Make sure the pickup has a Collider2D so the interaction radius can find it.
- Mobile pickup now prefers the same trigger overlap used by the item's built-in E prompt, so the button should work when the player is standing inside that prompt range.
- Pressing Interact or PickupItem will collect the closest nearby supported pickup.

11. Required tags
- Player
- Ground
- Item
- Door
- exitdoor

12. Important note
- Ground detection uses both Ground Layers and the Ground tag.
- Item pickup supports the project's existing pickup scripts and also the Item tag for generic pickups.
- Door opening can use the Door tag, exitdoor tag, DoorInteraction, Door.cs, FirstDoor, SecondDoor, ThirdDoor, FourthDoor, or ExitToScape.

13. Responsive Android buttons
- Add ResponsiveMobileButton to any UI Button that should resize for Android phones and tablets.
- Keep the button anchored to a corner like Bottom Right or Top Right so it stays pinned in place when the resolution changes.
- The script uses your authored button size from the 1080 x 1920 reference layout, then scales from screen width, height, or a matched mode.
- The button position is not changed by default. Your existing anchored position stays exactly as you set it.
- If you want an extra safe-area clamp for notched devices, enable Fit Inside Safe Area on that button.
- MobileSceneBootstrap now auto-configures the mobile canvas scaler and will auto-add ResponsiveMobileButton to buttons under the mobile canvas at runtime if the component is missing.
