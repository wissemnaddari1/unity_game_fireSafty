using System;

namespace Project.Core
{
    public enum PlatformMode { Desktop, VR }
    public enum ViewMode { FirstPerson, ThirdPerson }

    /// <summary>
    /// Pure camera-mode rules. VR is always first person (comfort: no forced camera motion);
    /// desktop toggles first/third person with V unless locked (e.g. during a cutscene).
    /// </summary>
    public sealed class CameraModeState
    {
        public PlatformMode Platform { get; private set; }
        public ViewMode View { get; private set; }
        public bool Locked { get; set; }
        public bool CanToggle => Platform == PlatformMode.Desktop && !Locked;

        public event Action<ViewMode> Changed;

        public CameraModeState(PlatformMode platform, ViewMode initial = ViewMode.FirstPerson)
        {
            Platform = platform;
            View = platform == PlatformMode.VR ? ViewMode.FirstPerson : initial;
        }

        public bool Toggle()
        {
            if (!CanToggle) return false;
            return Set(View == ViewMode.FirstPerson ? ViewMode.ThirdPerson : ViewMode.FirstPerson);
        }

        public bool Set(ViewMode view)
        {
            if (Platform == PlatformMode.VR && view == ViewMode.ThirdPerson) return false;
            if (view == View) return false;
            View = view;
            Changed?.Invoke(View);
            return true;
        }

        public void SetPlatform(PlatformMode platform)
        {
            Platform = platform;
            if (platform == PlatformMode.VR && View != ViewMode.FirstPerson)
            {
                View = ViewMode.FirstPerson;
                Changed?.Invoke(View);
            }
        }
    }
}
