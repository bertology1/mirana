namespace GameAtlas.App.Services;

/// <summary>A full-screen view that receives controller actions while it is shown.</summary>
public interface IInputView
{
    void OnAction(GameAction action);
    void OnShown();
}
