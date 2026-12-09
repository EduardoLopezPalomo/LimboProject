using System;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace StarterAssets
{
	public class StarterAssetsInputs : MonoBehaviour
	{
		[Header("Character Input Values")]
		public Vector2 move;
		public Vector2 look;
		public bool jump;
		public bool sprint;

		[Header("Movement Settings")]
		public bool analogMovement;

		[Header("Mouse Cursor Settings")]
		public bool cursorLocked = true;
		public bool cursorInputForLook = true;

		[Header("Ability Events")]
		public UnityEvent OnLightAttackEvent;
		public UnityEvent OnDashEvent;
		public UnityEvent OnParryPressedEvent;
		public UnityEvent OnParryReleasedEvent;

		public UnityEvent OnAbilityOneEvent;
        public UnityEvent OnAbilityTwoEvent;
        
        [Header("UI Events")]
		public UnityEvent OnPauseEvent;
		public UnityEvent OnAbilityMenuEvent;
		public UnityEvent OnOpenMapEvent;
		public UnityEvent OnBackEvent;
		
		private LockOn lockOnSystem;

		// T-075: the big map owns the screen while it is up, and the Player map stays active underneath
		// it (OpenMap lives on that map - M must still close the map), so once the mouse can reach the
		// drawing (drag-pan, wheel-zoom) the mouse-reachable combat actions would fire behind the paused
		// world: leftButton = LightAttack, rightButton = Parry, middleButton = LockOn, scroll = SwitchTarget.
		// A Parry stance started behind the map could even leak its window open on close. The gate sits in
		// the one seam every action already passes through - OnLightAttack's PossibleInteraction gate is the
		// precedent. Resolved once, warned once: the MapToggle lookup pattern.
		private MapService mapService;
		private bool mapLookupDone;
		private bool warnedNoMapService;

		/// <summary>True while the big map owns the screen. Public so a play-mode probe can assert the
		/// gate's condition without synthesising input events.</summary>
		public bool BigMapOwnsScreen()
		{
			if (!mapLookupDone)
			{
				mapLookupDone = true;
				mapService = FindFirstObjectByType<MapService>();
				if (mapService == null && !warnedNoMapService)
				{
					warnedNoMapService = true;
					Debug.LogWarning($"{name} found no MapService in the scene, so combat actions cannot be gated while the big map is open and a mouse click on the drawing would fire them behind the paused world (T-075).", this);
				}
			}
			return mapService != null && mapService.IsBigMapOpen;
		}

		private void Awake()
		{
			lockOnSystem = GetComponent<LockOn>();
		}

#if ENABLE_INPUT_SYSTEM
		public void OnMove(InputValue value)
		{
			MoveInput(value.Get<Vector2>());
		}

		public void OnLook(InputValue value)
		{
			if (cursorInputForLook)
			{
				LookInput(value.Get<Vector2>());
			}
		}

		public void OnJump(InputValue value)
		{
			JumpInput(value.isPressed);
		}

		public void OnSprintKeyboard(InputValue value)
		{
			sprint = value.isPressed;
		}

		public void OnSprintGamepad(InputValue value)
		{
			if (value.isPressed)
				sprint = !sprint;
		}
		
		public void OnLockOn(InputValue value)
		{
			if (BigMapOwnsScreen()) return; // T-075: middleButton reaches the map now
			if (value.isPressed) lockOnSystem.ToggleLockOn();
		}

		public void OnSwitchTarget(InputValue value)
		{
			if (BigMapOwnsScreen()) return; // T-075: the wheel is the map's zoom now; it must not also cycle lock-on
			float v = value.Get<float>();
			if (Mathf.Abs(v) > 0.5f)
				lockOnSystem.SwitchTarget(v);
		}

		public void OnLightAttack(InputValue value)
		{
			if (!value.isPressed) return;
			if (NpcPlayerDetection.PossibleInteraction) return;
			if (BigMapOwnsScreen()) return; // T-075: leftButton reaches the map drawing now - no attacks behind the paused world
			
			OnLightAttackEvent?.Invoke();
		}

		public void OnDash(InputValue value)
		{
			if (value.isPressed) OnDashEvent?.Invoke();
		}
		
		public void OnParry(InputValue value)
		{
			// T-075: gated on both halves - a stance started behind the map must not leak its window open on close.
			if (BigMapOwnsScreen()) return;
			if (value.isPressed)
				OnParryPressedEvent?.Invoke();
			else
				OnParryReleasedEvent?.Invoke();
		}

		public void OnAbilityOne(InputValue value)
		{
			if (value.isPressed) OnAbilityOneEvent?.Invoke();
		}

		public void OnAbilityTwo(InputValue value)
		{
			if (value.isPressed) OnAbilityTwoEvent?.Invoke();
		}
		
		public void OnPause(InputValue value)
		{
			if (value.isPressed) OnPauseEvent?.Invoke();
		}

		public void OnAbilityMenu(InputValue value)
		{
			if(value.isPressed) OnAbilityMenuEvent?.Invoke();
		}

		// OpenMap: the world map (M / leftShoulder). Handled by MapToggle.
		public void OnOpenMap(InputValue value)
		{
			if(value.isPressed) OnOpenMapEvent?.Invoke();
		}

		public void OnBack(InputValue value)
		{
			if(value.isPressed) OnBackEvent?.Invoke();
		}
#endif


        public void MoveInput(Vector2 newMoveDirection)
		{
			move = newMoveDirection;
		}

		public void LookInput(Vector2 newLookDirection)
		{
			look = newLookDirection;
		}

		public void JumpInput(bool newJumpState)
		{
			jump = newJumpState;
		}

		public void SprintInput(bool newSprintState)
		{
			sprint = newSprintState;
		}

		private UiCursorController cursorAuthority;
		private bool authorityLookupDone;

		private void OnApplicationFocus(bool hasFocus)
		{
			// T-075: the UiCursorController on the Player owns the cursor (D-12 Q2=B). Route the focus
			// re-assert to it instead of writing the lock here: an open menu must win over the re-lock,
			// and two writers on one property is the fight that rule exists to prevent. Lookup once per
			// session; the legacy line stays for any scene without an authority (menu-only scenes).
			if (!authorityLookupDone)
			{
				authorityLookupDone = true;
				cursorAuthority = FindFirstObjectByType<UiCursorController>();
			}

			if (cursorAuthority != null) cursorAuthority.ReassertCursor();
			else SetCursorState(cursorLocked);
		}

		private void SetCursorState(bool newState)
		{
			Cursor.lockState = newState ? CursorLockMode.Locked : CursorLockMode.None;
		}
	}

}