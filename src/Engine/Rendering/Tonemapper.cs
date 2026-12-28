namespace Phonolite.Rendering;

/// <summary>
/// The curve that fits any brightness into what a screen can show, like a soft clipper on the master. They also differ in
/// overall brightness, so adjust the exposure when you compare them. The numbers are also in tonemap.slang.
/// </summary>
public enum Tonemapper
{
    Reinhard = 0,   // simple and flat. Strong colours stay harsh or change hue
    Aces = 1,       // like film: strong contrast
    AgX = 2,        // softer. Very bright colours fade to white, like in a real camera
}
