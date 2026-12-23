using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.GameScreens;
using Ship_Game.GameScreens.Espionage;
using Ship_Game.GameScreens.Armory;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    public sealed class EmpireUIOverlay
    {
        public Empire Player;
        Rectangle res1;
        Rectangle res2;
        Rectangle res3;
        Rectangle res4;
        Rectangle res5;
        Array<Button> Buttons = new Array<Button>();
        bool LowRes;
        UniverseScreen Universe;

        public EmpireUIOverlay(Empire playerEmpire, GraphicsDevice device, UniverseScreen universe)
        {
            Player = playerEmpire;
            Universe = universe;

            var iRes1 = ResourceManager.Texture("EmpireTopBar/empiretopbar_res1");
            var iRes2 = ResourceManager.Texture("EmpireTopBar/empiretopbar_res2");
            var iRes3 = ResourceManager.Texture("EmpireTopBar/empiretopbar_res3");
            var iRes4 = ResourceManager.Texture("EmpireTopBar/empiretopbar_res4");
            var iRes5 = ResourceManager.Texture("EmpireTopBar/empiretopbar_res5");

            Vector2 Cursor = Vector2.Zero;
            res1 = new Rectangle((int)Cursor.X, 2, iRes1.Width, iRes1.Height);
            Cursor.X = Cursor.X + iRes1.Width;

            res2 = new Rectangle((int)Cursor.X, 2, iRes2.Width, iRes2.Height);
            Cursor.X = Cursor.X + iRes2.Width;

            res3 = new Rectangle((int)Cursor.X, 2, iRes3.Width, iRes3.Height);
            Cursor.X = Cursor.X + iRes3.Width;

            res4 = new Rectangle((int)Cursor.X, 2, iRes4.Width, iRes4.Height);
            Cursor.X = Cursor.X + iRes4.Width;

            Cursor.X = Universe.ScreenWidth - iRes5.Width;
            res5 = new Rectangle((int)Cursor.X, 2, iRes5.Width, iRes5.Height);

            Button r1 = new Button();
            r1.Rect = res1;
            r1.NormalTexture  = ResourceManager.Texture("EmpireTopBar/empiretopbar_res1");
            r1.HoverTexture   = ResourceManager.Texture("EmpireTopBar/empiretopbar_res1_hover");
            r1.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_res1_press");
            r1.launches = "Research";
            Buttons.Add(r1);

            Button r2 = new Button();
            r2.Rect = res2;
            r2.NormalTexture  = ResourceManager.Texture("EmpireTopBar/empiretopbar_res2");
            r2.HoverTexture   = ResourceManager.Texture("EmpireTopBar/empiretopbar_res2");
            r2.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_res2");
            r2.launches = "Research";
            Buttons.Add(r2);

            Button r3 = new Button();
            r3.Rect = res3;
            r3.NormalTexture  = ResourceManager.Texture("EmpireTopBar/empiretopbar_res3");
            r3.HoverTexture   = ResourceManager.Texture("EmpireTopBar/empiretopbar_res3_hover");
            r3.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_res3_press");
            r3.launches = "Budget";
            Buttons.Add(r3);

            Button r4 = new Button();
            r4.Rect = res4;
            r4.NormalTexture  = ResourceManager.Texture("EmpireTopBar/empiretopbar_res4");
            r4.HoverTexture   = ResourceManager.Texture("EmpireTopBar/empiretopbar_res4");
            r4.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_res4");
            r4.launches = "Budget";
            Buttons.Add(r4);

            Button r5 = new Button();
            r5.Rect = res5;
            r5.NormalTexture  = ResourceManager.Texture("EmpireTopBar/empiretopbar_res5");
            r5.HoverTexture   = ResourceManager.Texture("EmpireTopBar/empiretopbar_res5");
            r5.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_res5");
            Buttons.Add(r5);

            // ShipList + Fleets are optional top-bar buttons that only fit on wider screens.
            // Add as many as the free span between the money panel (res4) and the right
            // panel (res5) can hold, prioritizing Fleets over ShipList. The always-present
            // cluster (Shipyard, Armory, Empire, Espionage, Diplomacy) spans ~890px with
            // its gaps; each extra 168px button costs another 173px (button + 5px gap). The whole
            // cluster is then centered in the available span.
            float rangeForButtons = r5.Rect.X - (r4.Rect.X + r4.Rect.Width);
            int btnWidth = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Width;
            int btnHeight = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Height;
            const int groupGap = 20;
            // Shipyard..Diplomacy: 5 buttons plus their gaps (5 + 20 + 20 + 5, set below).
            float baseClusterWidth = 5 * btnWidth + 5 + groupGap + groupGap + 5;
            const float extraButtonPadding = 10f; // breathing room so buttons don't kiss the panels
            float extraButtonStride = btnWidth + 5f;

            int extraButtons = 0;
            if (rangeForButtons >= baseClusterWidth + 2f * extraButtonStride + extraButtonPadding)
                extraButtons = 2; // room for ShipList + Fleets
            else if (rangeForButtons >= baseClusterWidth + extraButtonStride + extraButtonPadding)
                extraButtons = 1; // room for Fleets only

            float clusterWidth = baseClusterWidth + extraButtons * extraButtonStride;
            Cursor.X = r4.Rect.X + r4.Rect.Width + (rangeForButtons - clusterWidth) / 2f;

            if (extraButtons >= 2)
            {
                Button ShipList = new Button();
                ShipList.Rect = new Rectangle((int)Cursor.X, 2, btnWidth, btnHeight);
                ShipList.NormalTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military");
                ShipList.HoverTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military_hover");
                ShipList.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military_pressed");
                ShipList.Text = Localizer.Token(GameText.ShipsArray);
                ShipList.launches = "ShipList";
                Buttons.Add(ShipList);
                Cursor.X += extraButtonStride;
            }

            if (extraButtons >= 1)
            {
                Button Fleets = new Button();
                Fleets.Rect = new Rectangle((int)Cursor.X, 2, btnWidth, btnHeight);
                Fleets.NormalTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military");
                Fleets.HoverTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military_hover");
                Fleets.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military_pressed");
                Fleets.Text = Localizer.Token(GameText.Fleets);
                Fleets.launches = "Fleets";
                Buttons.Add(Fleets);
                Cursor.X += extraButtonStride;
            }

            Button Shipyard = new Button();
            Shipyard.Rect = new Rectangle((int)Cursor.X, 2, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Width, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Height);
            Shipyard.NormalTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military");
            Shipyard.HoverTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military_hover");
            Shipyard.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military_pressed");
            Shipyard.Text = Localizer.Token(GameText.Shipyard);
            Shipyard.launches = "Shipyard";
            Buttons.Add(Shipyard);
            Cursor.X = Cursor.X + ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_hover").Width + 5;

            Button armory = new Button();
            armory.Rect = new Rectangle((int)Cursor.X, 2, btnWidth, btnHeight);
            armory.NormalTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military");
            armory.HoverTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military_hover");
            armory.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_military_pressed");
            armory.Text = Localizer.Token(GameText.Armory);
            armory.launches = "Armory";
            Buttons.Add(armory);
            Cursor.X = Cursor.X + ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_hover").Width + groupGap;

            Button empire = new Button();
            empire.Rect = new Rectangle((int)Cursor.X, 2, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Width, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Height);
            empire.NormalTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px");
            empire.HoverTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_hover");
            empire.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_pressed");
            empire.launches = "Empire";
            empire.Text = Localizer.Token(GameText.Empire);
            Buttons.Add(empire);
            Cursor.X = Cursor.X + ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_hover").Width + groupGap;

            Button Espionage = new Button();
            Espionage.Rect = new Rectangle((int)Cursor.X, 2, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Width, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Height);
            Espionage.NormalTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_dip");
            Espionage.HoverTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_dip_hover");
            Espionage.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_dip_pressed");
            Espionage.Text = Localizer.Token(GameText.Espionage2);
            Espionage.launches = "Espionage";
            Buttons.Add(Espionage);
            Cursor.X = Cursor.X + ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_hover").Width + 5;

            Button Diplomacy = new Button();
            Diplomacy.Rect = new Rectangle((int)Cursor.X, 2, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Width, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px").Height);
            Diplomacy.NormalTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_dip");
            Diplomacy.HoverTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_dip_hover");
            Diplomacy.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_dip_pressed");
            Diplomacy.launches = "Diplomacy";
            Diplomacy.Text = Localizer.Token(GameText.Diplomacy);
            Buttons.Add(Diplomacy);
            Cursor.X = Cursor.X + (ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_168px_hover").Width + 7);

            Button MainMenu = new Button();
            MainMenu.Rect = new Rectangle((int)MainMenuButtonX(Universe.ScreenWidth), 39, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_132px").Width, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_132px").Height);
            MainMenu.NormalTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_132px_menu");
            MainMenu.HoverTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_132px_menu_hover");
            MainMenu.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_132px_menu_pressed");
            MainMenu.launches = "Main Menu";
            MainMenu.Text = Localizer.Token(GameText.MainMenu);
            Buttons.Add(MainMenu);
            Cursor.X = Cursor.X + (ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_132px_hover").Width + 5);

            Button Help = new Button();
            Help.Rect = new Rectangle(res5.X + 72, 64, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_68px").Width, ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_132px").Height);
            Help.NormalTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_68px_menu");
            Help.HoverTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_68px_menu_hover");
            Help.PressedTexture = ResourceManager.Texture("EmpireTopBar/empiretopbar_btn_68px_menu_pressed");
            Help.Text = "Help";
            Help.launches = "?";
            Buttons.Add(Help);
        }

        public void Draw(SpriteBatch batch)
        {
            if (Universe.IsExiting || Universe.IsDisposed)
                return;

            Vector2 textCursor = new Vector2();
            foreach (Button b in Buttons)
            {
                if (!string.IsNullOrEmpty(b.Text))
                {
                    textCursor.X = b.Rect.X + b.Rect.Width / 2 - Fonts.Arial12Bold.MeasureString(b.Text).X / 2f;
                    textCursor.Y = b.Rect.Y + b.Rect.Height / 2 - Fonts.Arial12Bold.LineSpacing / 2 - (LowRes ? 1 : 0);
                }
                if (b.State == PressState.Normal)
                {
                    batch.Draw(b.NormalTexture, b.Rect, Color.White);
                    if (string.IsNullOrEmpty(b.Text))
                    {
                        continue;
                    }
                    batch.DrawString(Fonts.Arial12Bold, b.Text, textCursor, new Color(255, 240, 189));
                }
                else if (b.State != PressState.Hover)
                {
                    if (b.State != PressState.Pressed)
                    {
                        continue;
                    }
                    batch.Draw(b.PressedTexture, b.Rect, Color.White);
                    if (string.IsNullOrEmpty(b.Text))
                    {
                        continue;
                    }
                    textCursor.Y = textCursor.Y + 1f;
                    batch.DrawString(Fonts.Arial12Bold, b.Text, textCursor, new Color(255, 240, 189));
                }
                else
                {
                    batch.Draw(b.HoverTexture, b.Rect, Color.White);
                    if (string.IsNullOrEmpty(b.Text))
                    {
                        continue;
                    }
                    batch.DrawString(Fonts.Arial12Bold, b.Text, textCursor, new Color(255, 240, 189));
                }
            }

            string money = Player.Money.GetNumberString(compact: true);
            float damoney = Player.EstimateNetIncomeAtTaxRate(Player.data.TaxRate);
            string sign = damoney > 0f ? "+" : "";
            string moneyText = $"{money} ({sign}{damoney.String(1)})";
            textCursor.X = res4.X + res2.Width - 30 - Fonts.Arial12Bold.MeasureString(moneyText).X;
            textCursor.Y = res2.Height / 2 - Fonts.Arial12Bold.LineSpacing / 2;
            batch.DrawString(Fonts.Arial12Bold, moneyText, textCursor, new Color(255, 240, 189));

            var starDatePos = new Vector2(res5.X + 75, textCursor.Y);
            string starDateText = LowRes ? Universe.StarDateString : "StarDate: " + Universe.StarDateString;
            batch.DrawString(Fonts.Arial12Bold, starDateText, starDatePos, new Color(255, 240, 189));

            if (Player.Research.NoTopic)
            {
                textCursor.X = res2.X + res2.Width - 30 - Fonts.Arial12Bold.MeasureString(Localizer.Token(GameText.Choose)+"...").X;
                textCursor.Y = res2.Height / 2 - Fonts.Arial12Bold.LineSpacing / 2;
                batch.DrawString(Fonts.Arial12Bold, Localizer.Token(GameText.Choose)+"...", textCursor, new Color(255, 240, 189));
            }
            else
            {
                int xOffset = (int)(Player.Research.Current.PercentResearched * res2.Width);
                Rectangle gradientSourceRect = res2;
                gradientSourceRect.X = 159 - xOffset;
                Universe.ScreenManager.SpriteBatch.Draw(ResourceManager.Texture("EmpireTopBar/empiretopbar_res2_gradient"), new Rectangle(res2.X, res2.Y, res2.Width, res2.Height), gradientSourceRect, Color.White);
                Universe.ScreenManager.SpriteBatch.Draw(ResourceManager.Texture("EmpireTopBar/empiretopbar_res2_over"), res2, Color.White);
                string research = Player.Research.Current.Progress.GetNumberString(compact: true);
                string resCost = Player.Research.Current.TechCost.GetNumberString(compact: true);
                float plusRes = Player.Research.NetResearch;
                float x = res2.X + res2.Width - 30;
                Graphics.Font arial12Bold = Fonts.Arial12Bold;
                bool disrupted = Player.Research.DisruptionMultiplier < 1f;
                Color baseColor = new Color(255, 240, 189);
                textCursor.Y = res2.Height / 2 - Fonts.Arial12Bold.LineSpacing / 2;
                if (disrupted)
                {
                    string baseText = $"{research}/{resCost} ";
                    string netText = $"(+{plusRes.String(1)})";
                    int iconSize = (int)((res2.Height - 6) * 0.6f);
                    const int iconPad = 4;
                    Color netColor = new Color(255, 96, 96);
                    float baseW = arial12Bold.MeasureString(baseText).X;
                    float netW  = arial12Bold.MeasureString(netText).X;
                    textCursor.X = x - (baseW + netW + iconPad + iconSize);
                    batch.DrawString(arial12Bold, baseText, textCursor, baseColor);
                    float netX = textCursor.X + baseW;
                    batch.DrawString(arial12Bold, netText, new Vector2(netX, textCursor.Y), netColor);
                    float iconX = netX + netW + iconPad;
                    var iconRect = new Rectangle((int)iconX, res2.Y -3 + (res2.Height - iconSize) / 2, iconSize, iconSize);
                    batch.Draw(ResourceManager.Texture("UI/icon_spy_small"), iconRect, netColor);
                }
                else
                {
                    string text = $"{research}/{resCost} (+{plusRes.String(1)})";
                    textCursor.X = x - arial12Bold.MeasureString(text).X;
                    batch.DrawString(arial12Bold, text, textCursor, baseColor);
                }
            }
        }

        // @return true if input was captured
        public bool HandleInput(InputState input)
        {
            if (!GlobalStats.TakingInput)
            {
                if (input.KeyPressed(Keys.R))
                {
                    GameAudio.EchoAffirmative();
                    Universe.ScreenManager.AddScreen(new ResearchScreenNew(Universe, Universe, this));
                    return true;
                }
                if (input.KeyPressed(Keys.T))
                {
                    GameAudio.EchoAffirmative();
                    Universe.ScreenManager.AddScreen(new BudgetScreen(Universe));
                    return true;
                }
                if (input.KeyPressed(Keys.Y))
                {
                    GameAudio.EchoAffirmative();
                    Universe.ScreenManager.AddScreen(new ShipDesignScreen(Universe, this));
                    return true;
                }
                if (input.KeyPressed(Keys.U))
                {
                    GameAudio.EchoAffirmative();
                    Universe.ScreenManager.AddScreen(new EmpireManagementScreen(Universe, this));
                    return true;
                }
                if (input.KeyPressed(Keys.I))
                {
                    GameAudio.EchoAffirmative();
                    Universe.ScreenManager.AddScreen(new MainDiplomacyScreen(Universe));
                    return true;
                }
                if (input.KeyPressed(Keys.O))
                {
                    GameAudio.EchoAffirmative();
                    Universe.ScreenManager.AddScreen(new GamePlayMenuScreen(Universe));
                    return true;
                }
                if (input.KeyPressed(Keys.E))
                {
                    GameAudio.EchoAffirmative();
                    if (Universe.Player.LegacyEspionageEnabled)
                        Universe.ScreenManager.AddScreen(new EspionageScreen(Universe));
                    else
                        Universe.ScreenManager.AddScreen(new InfiltrationScreen(Universe));
                    return true;
                }
                if (input.KeyPressed(Keys.Home))
                {
                    if (Player.GetCurrentCapital(out Planet capital))
                    {
                        GameAudio.SubBassWhoosh();
                        Universe.SetSelectedPlanet(capital);
                        Universe.CamDestination = new Vector3d(capital.Position.X, capital.Position.Y + 400f, 9000);
                    }
                    else
                    {
                        GameAudio.NegativeClick();
                    }
                    return true;
                }
            }

            foreach (Button b in Buttons)
            {
                if (!b.Rect.HitTest(input.CursorPosition))
                {
                    b.State = PressState.Normal;
                }
                else
                {
                    if (b.launches != null)
                    {
                        switch (b.launches)
                        {
                            case "Research":
                                {
                                    ToolTip.CreateTooltip(Localizer.Token(GameText.ResearchScreen) + "\n\n" + Localizer.Token(GameText.CurrentResearch) + ": " + Player.Research.TopicLocText.Text, "R");
                                    break;
                                }
                            case "Budget":
                                {
                                    ToolTip.CreateTooltip(GameText.EconomicOverview2, "T");
                                    break;
                                }
                            case "Main Menu":
                                {
                                    ToolTip.CreateTooltip(GameText.OpensTheMainMenu, "O");
                                    break;
                                }
                            case "Shipyard":
                                {
                                    ToolTip.CreateTooltip(GameText.OpensTheShipyard, "Y");
                                    break;
                                }
                            case "Armory":
                                {
                                    ToolTip.CreateTooltip(GameText.OpensTheArmory);
                                    break;
                                }
                            case "Empire":
                                {
                                    ToolTip.CreateTooltip(GameText.OpensTheEmpireOverviewScreen, "U");
                                    break;
                                }
                            case "Diplomacy":
                                {
                                    ToolTip.CreateTooltip(GameText.OpensTheDiplomacyOverviewScreen, "I");
                                    break;
                                }
                            case "Espionage":
                                {
                                    ToolTip.CreateTooltip(GameText.OpensTheEspionageManagementScreen, "E");
                                    break;
                                }
                            case "ShipList":
                                {
                                    ToolTip.CreateTooltip(GameText.OpensTheShipRoster, "K");
                                    break;
                                }
                            case "Fleets":
                                {
                                    ToolTip.CreateTooltip(GameText.OpensTheFleetManager, "J");
                                    break;
                                }
                            case "?":
                                {
                                    ToolTip.CreateTooltip(GameText.OpensTheHelpMenu, "F1");
                                    break;
                                }
                        }
                    }
                    if (b.State != PressState.Hover && b.State != PressState.Pressed)
                    {
                        GameAudio.MouseOver();
                    }
                    b.State = PressState.Hover;
                    if (input.LeftMouseHeldDown)
                    {
                        b.State = PressState.Pressed;
                    }
                    if (input.InGameSelect)
                    {
                        if (b.launches == null)
                        {
                            continue;
                        }
                        Open(b.launches);
                        return true;
                    }
                }
            }
            return false;
        }

        public static float MainMenuButtonX(float screenWidth)
            => (int)(screenWidth - ResourceManager.Texture("EmpireTopBar/empiretopbar_res5").Width) + 52;

        public GameScreen Open(string launches)
        {
            GameScreen screen = null;
            if (launches == "Research")
                screen = new ResearchScreenNew(Universe, Universe, this);
            else if (launches == "Budget")
                screen = new BudgetScreen(Universe);
            else if (launches == "Main Menu")
                screen = new GamePlayMenuScreen(Universe);
            else if (launches == "Shipyard")
                screen = new ShipDesignScreen(Universe, this);
            else if (launches == "Armory")
                screen = new ArmoryScreen(Universe, this);
            else if (launches == "Fleets")
                screen = new FleetDesignScreen(Universe, this);
            else if (launches == "ShipList")
                screen = new ShipListScreen(Universe, this);
            else if (launches == "Empire")
                screen = new EmpireManagementScreen(Universe, this);
            else if (launches == "Diplomacy")
                screen = new MainDiplomacyScreen(Universe);
            else if (launches == "Espionage")
                screen = Universe.Player.LegacyEspionageEnabled ? new EspionageScreen(Universe) : new InfiltrationScreen(Universe);
            else if (launches == "?")
                screen = new Codex.CodexScreen(Universe);

            if (screen == null)
                return null;
            if (launches == "?")
                GameAudio.TacticalPause();
            else
                GameAudio.EchoAffirmative();
            Universe.ScreenManager.AddScreen(screen);
            return screen;
        }

        // TODO: This is utterly retarded, needs a complete rewrite
        public bool HandleInput(InputState input, GameScreen caller)
        {
            foreach (Button b in Buttons)
            {
                if (!b.Rect.HitTest(input.CursorPosition))
                {
                    b.State = PressState.Normal;
                }
                else
                {
                    if (b.State != PressState.Hover && b.State != PressState.Pressed)
                    {
                        GameAudio.MouseOver();
                    }
                    b.State = input.LeftMouseHeldDown ? PressState.Pressed : PressState.Hover;

                    if (input.LeftMouseClick)
                    {
                        if (caller is ArmoryScreen armory)
                        {
                            if (b.launches != null && b.launches != "Armory")
                                armory.ExitToMenu(b.launches);
                            return true;
                        }
                        if (caller is not ShipDesignScreen && caller is not FleetDesignScreen)
                        {
                            caller.ExitScreen();
                        }
                        else if (b.launches != "Shipyard" && b.launches != "Fleets")
                        {
                            if (caller is ShipDesignScreen shipDesigner)
                            {
                                shipDesigner.ExitToMenu(b.launches);
                            }
                            else if (caller is FleetDesignScreen fleetDesigner)
                            {
                                fleetDesigner.ExitScreen();
                            }
                            return true;
                        }
                        else if (caller is FleetDesignScreen fleetDesigner && b.launches != "Fleets")
                        {
                            fleetDesigner.ExitScreen();
                        }
                        else if (caller is ShipDesignScreen shipDesigner && b.launches != "Shipyard")
                        {
                            shipDesigner.ExitScreen();
                        }

                        if (b.launches == null)
                        {
                            continue;
                        }

                        if (b.launches == "Research")
                        {
                            GameAudio.EchoAffirmative();
                            if (!(caller is ResearchScreenNew))
                            {
                                Universe.ScreenManager.AddScreen(new ResearchScreenNew(Universe, Universe, this));
                            }
                        }
                        else if (b.launches == "Budget")
                        {
                            GameAudio.EchoAffirmative();
                            if (!(caller is BudgetScreen))
                            {
                                Universe.ScreenManager.AddScreen(new BudgetScreen(Universe));
                            }
                        }
                        else if (b.launches == "Main Menu")
                        {
                            GameAudio.EchoAffirmative();
                            Universe.ScreenManager.AddScreen(new GamePlayMenuScreen(Universe));
                        }
                        else if (b.launches == "Shipyard")
                        {
                            if (caller is ShipDesignScreen)
                            {
                                continue;
                            }
                            GameAudio.EchoAffirmative();
                            Universe.ScreenManager.AddScreen(new ShipDesignScreen(Universe, this));
                        }
                        else if (b.launches == "Fleets")
                        {
                            if (caller is FleetDesignScreen)
                            {
                                continue;
                            }
                            GameAudio.EchoAffirmative();
                            Universe.ScreenManager.AddScreen(new FleetDesignScreen(Universe, this));
                        }
                        else if (b.launches == "Empire")
                        {
                            Universe.ScreenManager.AddScreen(new EmpireManagementScreen(Universe, this));
                            GameAudio.EchoAffirmative();
                        }
                        else if (b.launches == "Diplomacy")
                        {
                            Universe.ScreenManager.AddScreen(new MainDiplomacyScreen(Universe));
                            GameAudio.EchoAffirmative();
                        }
                        else if (b.launches == "?")
                        {
                            GameAudio.TacticalPause();
                            Universe.ScreenManager.AddScreen(new Codex.CodexScreen(Universe));
                        }
                        return true; // input captured
                    }
                }
            }
            return false;
        }

        public void Update(float elapsedTime)
        {
        }

        public class Button
        {
            public Rectangle Rect;
            public PressState State;
            public SubTexture NormalTexture;
            public SubTexture HoverTexture;
            public SubTexture PressedTexture;
            public string Text = "";
            public string launches;
        }

        public enum PressState
        {
            Normal,
            Hover,
            Pressed
        }
    }
}
