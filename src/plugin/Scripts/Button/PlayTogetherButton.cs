using TeamBonk.Scripts.Modal;

namespace TeamBonk.Scripts.Button
{
    public class PlayTogetherButton : MyButtonNormal
    {
        private MainMenu mainMenu;

        public override void OnClick()
        {
            LobbyPanel.Open(mainMenu);
        }

        public void SetMainMenu(MainMenu menu)
        {
            mainMenu = menu;
        }
    }
}
