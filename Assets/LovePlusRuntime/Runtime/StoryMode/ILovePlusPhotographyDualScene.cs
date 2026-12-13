namespace LovePlus.Scenario
{
    //Optional native Scene3D/background pair, not inferred from a Unity Camera.
    public interface ILovePlusPhotographyDualScene
    {
        int HardwarePosition { get; }
        void SetSceneVisible(int screen,bool visible);
        void SetBackgroundVisible(int screen,bool visible);
    }
}
