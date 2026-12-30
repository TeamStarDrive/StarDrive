using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDUtils;
using Ship_Game.Audio;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    public enum MessageBoxButtons
    {
        Default, // Ok / Cancel
        Ok, // only OK
    }

    public class MessageBoxScreen : GameScreen
    {
        readonly UIButton Ok;
        readonly UIButton Cancel;

        float Timer;
        readonly bool Timed;
        
        string Message;
        readonly string Original;
        string ToAppend;
        readonly int BoxWidth;

        public Action Accepted;
        public Action Cancelled;

        public MessageBoxScreen(GameScreen parent, string message,
                                MessageBoxButtons buttons = MessageBoxButtons.Default, int width = 270)
            : this(parent, message, Localizer.Token(GameText.Ok), Localizer.Token(GameText.Cancel), buttons, width)
        {
        }

        public MessageBoxScreen(GameScreen parent, GameText message, string okText, string cancelText, ButtonStyle buttonStyle = ButtonStyle.Small)
            : this(parent, Localizer.Token(message), okText, cancelText, buttonStyle: buttonStyle)
        {
        }

        public MessageBoxScreen(GameScreen parent, string message, float timer,
                                MessageBoxButtons buttons = MessageBoxButtons.Default)
            : this(parent, message, Localizer.Token(GameText.Ok), Localizer.Token(GameText.Cancel), buttons)
        {
            Timed = true;
            Timer = timer;
        }

        public MessageBoxScreen(GameScreen parent, string message, string okText, string cancelText,
                                MessageBoxButtons buttons = MessageBoxButtons.Default, int width = 270,
                                ButtonStyle buttonStyle = ButtonStyle.Small)
            : base(parent, toPause: parent as UniverseScreen /*only pause if message box is shown on top of universe*/)
        {
            Original = message;
            Message = message;
            IsPopup = true;
            TransitionOnTime = 0.25f;
            TransitionOffTime = 0.25f;

            Ok = Button(buttonStyle, Vector2.Zero, okText, OnOkClicked);
            if (buttons == MessageBoxButtons.Default)
                Cancel = Button(buttonStyle, Vector2.Zero, cancelText, OnCancelClicked);
            // wide enough for its buttons side by side (4063)
            BoxWidth = Math.Max(width, (int)(Ok.Width + (Cancel?.Width ?? 0f)) + 30);
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2 / 3);

            Message = Fonts.Arial12Bold.ParseText(Original + ToAppend, BoxWidth - 20);
            Vector2 msgSize = Fonts.Arial12Bold.MeasureString(Message);
            var r = new Rectangle(ScreenWidth / 2 - BoxWidth/2, ScreenHeight / 2 - (int)(msgSize.Y + 40f) / 2,
                                  BoxWidth, (int)(msgSize.Y + 40f) + 15);

            var textPosition = new Vector2(r.X + r.Width / 2 - Fonts.Arial12Bold.MeasureString(Message).X / 2f, r.Y + 10);

            Ok.SetAbsPos(r.X + r.Width / 2 + 5, r.Y + r.Height - 28);
            Cancel?.SetAbsPos(r.X + r.Width / 2 - 5 - Cancel.Width, r.Y + r.Height - 28);

            batch.SafeBegin();
            batch.FillRectangle(r, Color.Black);
            batch.DrawRectangle(r, Color.Orange);
            batch.DrawString(Fonts.Arial12Bold, Message, textPosition, Color.White);
            base.Draw(batch, elapsed);
            batch.SafeEnd();
        }

        void OnOkClicked(UIButton b)
        {
            Accepted?.Invoke();
            GameAudio.AffirmativeClick();
            ExitScreen();
        }

        void OnCancelClicked(UIButton b)
        {
            Cancelled?.Invoke();
            ExitScreen();
        }

        public override bool HandleInput(InputState input)
        {
            if (input.MenuSelect)
            {
                Accepted?.Invoke();
                ExitScreen();
                return true;
            }
            if (input.MenuCancel)
            {
                Cancelled?.Invoke();
                ExitScreen();
                return true;
            }
            return base.HandleInput(input);
        }

        public override void Update(float fixedDeltaTime)
        {
            Timer -= fixedDeltaTime;
            if (Timed && !IsExiting)
            {
                ToAppend = string.Concat(" ", Timer.String(0), " ", Localizer.Token(GameText.Seconds));
                if (Timer <= 0f)
                {
                    Cancelled?.Invoke();
                    ExitScreen();
                }
            }
            base.Update(fixedDeltaTime);
        }
    }
}
