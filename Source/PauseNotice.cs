using TMPro;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class CoopMenu
    {
        const float pauseWidth = 420, pauseGap = 16, pauseTop = 310;
        RectTransform pauseScreen, pauseCard;
        bool smallPause;

        internal void ClearPause()
        {
            if (!pauseScreen) return;
            pauseScreen.gameObject.SetActive(false);
            Object.Destroy(pauseScreen.gameObject);
            pauseScreen = pauseCard = null;
        }

        internal void PauseNotice(Session s)
        {
            // Offline menus can stop the clock without anyone choosing Pause.
            if (s?.paused != true || !s.running || s.disconnected || !font)
            {
                ClearPause();
                return;
            }

            var menu = s.GameMenu;
            bool small = open || morning || menu && menu.open;
            if (!pauseScreen || smallPause != small) DrawPause(s.Hosting, small);
            if (!small) return;

            // A save warning and the pause label share the space above F7.
            var notice = open && toast ? (RectTransform)toast.transform.parent : null;
            float left = notice ? -(notice.sizeDelta.x + pauseGap) / 2 : 0;
            if (pauseCard.anchoredPosition.x != left) pauseCard.anchoredPosition = new Vector2(left, pauseTop);
        }

        void DrawPause(bool host, bool small)
        {
            ClearPause();
            smallPause = small;
            pauseScreen = Canvas("Farm paused");
            pauseScreen.GetComponent<Canvas>().sortingOrder = small ? 30001 : 29999;
            if (!small)
            {
                var shade = ImageAt(pauseScreen, null);
                shade.color = new Color(.08f, .04f, .09f, .44f);
                shade.raycastTarget = false;
            }

            bool hint = host && !small;
            float height = small ? 66 : hint ? 140 : 108;
            pauseCard = Box(pauseScreen, "Pause", pauseWidth, height, small ? pauseTop : 0);
            var bg = ImageAt(pauseCard, board);
            bg.color = new Color(1, .84f, .76f);
            bg.raycastTarget = false;

            var title = Box(pauseCard, "Status", pauseWidth, small ? 44 : 64, hint ? 18 : 0);
            var label = Caption(title, host ? "You paused the game" : "The host paused the game", small ? 29 : 41);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.color = new Color32(102, 49, 56, 255);
            float width = small ? pauseWidth : Mathf.Clamp(label.preferredWidth + 144, 440, 720);
            pauseCard.sizeDelta = new Vector2(width, height);
            title.anchoredPosition += Vector2.right * 22;
            label.rectTransform.sizeDelta = new Vector2(width - 112, title.sizeDelta.y);
            for (int i = 0; i < 2; i++)
            {
                var bar = Box(pauseCard, "Bar", small ? 6 : 8, small ? 22 : 30);
                bar.anchoredPosition = new Vector2(42 - width / 2 + i * 14, title.anchoredPosition.y);
                var stripe = ImageAt(bar, null);
                stripe.color = label.color;
                stripe.raycastTarget = false;
            }
            if (hint)
            {
                var keys = Caption(Box(pauseCard, "Controls", width - 50, 40, -28), "", 26);
                keys.text = "F7 / Select   >   " + Language.Say("Resume");
                keys.color = label.color;
            }
        }
    }
}
