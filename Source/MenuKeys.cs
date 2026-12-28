using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace LlamaCoop
{
    internal sealed partial class CoopMenu
    {
        // On the title screen the sign gives up focus but the player actions stay on.
        InputProvider menuInput;
        InputProvider Bindings => silenced ?? menuInput ?? Session.Controls();

        // The player actions are off on the farm. Their bindings still work.
        static bool Pressed(InputAction action, bool held, bool padOnly = false)
        {
            foreach (var control in action.controls)
            {
                if (!(control is ButtonControl button) || button.device is Mouse) continue;
                if (padOnly && !(button.device is Gamepad)) continue;
                if (held ? button.isPressed : button.wasPressedThisFrame) return true;
            }
            return false;
        }

        // Back can be a letter someone is typing.
        bool PadBack()
        {
            var input = Bindings;
            if (input != null) return Pressed(input._input.Player.Escape, false, padOnly: true);
            return Gamepad.current?.buttonEast.wasPressedThisFrame == true;
        }

        bool BackKey(bool held=false)
        {
            var input = Bindings;
            if (input != null) return Pressed(input._input.Player.Escape, held);
            var key=Keyboard.current?.escapeKey;
            var pad=Gamepad.current?.buttonEast;
            return held ? key?.isPressed==true || pad?.isPressed==true
                        : key?.wasPressedThisFrame==true || pad?.wasPressedThisFrame==true;
        }

        bool ChooseKey(bool held=false)
        {
            var enter=Keyboard.current?.enterKey;
            if((held?enter?.isPressed:enter?.wasPressedThisFrame)==true)return true;
            var input = Bindings;
            if (input != null) return Pressed(input._input.Player.Interact, held);
            var pad=Gamepad.current?.buttonSouth;
            return (held?pad?.isPressed:pad?.wasPressedThisFrame)==true;
        }

        int MenuDirection()
        {
            var pad=Gamepad.current;
            float stick=pad?.leftStick.y.ReadValue()??0;
            var input = Bindings;
            if (input != null)
            {
                var player = input._input.Player;
                if(Pressed(player.Up,true) || stick>.6f)return -1;
                if(Pressed(player.Down,true) || stick<-.6f)return 1;
                return 0;
            }
            var kb=Keyboard.current;
            if(kb?.upArrowKey.isPressed==true || pad?.dpad.up.isPressed==true || stick>.6f)return -1;
            if(kb?.downArrowKey.isPressed==true || pad?.dpad.down.isPressed==true || stick<-.6f)return 1;
            return 0;
        }
    }
}
