namespace Orvik.Desktop.Pages;

public interface IPage
{
    /// <summary>Вызывается каждый раз, когда страница показывается пользователю.</summary>
    void OnShown();
}
