namespace Madden08.API.Domain.Playbook;

/// <summary>
/// Route command types for the 4-byte packed route point format.
/// The high bit (0x80) indicates route termination.
/// </summary>
public enum RouteCommand : byte
{
    /// <summary>Basic blocking assignment</summary>
    Block = 0x03,

    /// <summary>Standard movement point</summary>
    RunPoint = 0x13,

    /// <summary>Route pattern definition point</summary>
    PatternPoint = 0x14,

    /// <summary>Hold position / wait</summary>
    Hold = 0x1E,

    /// <summary>Zone coverage offset (defensive)</summary>
    ZoneOffset = 0x1F,

    /// <summary>Zone coverage target (defensive)</summary>
    ZoneTarget = 0x21,

    /// <summary>Blocking assignment point</summary>
    BlockingPoint = 0x25,

    /// <summary>Directional endpoint</summary>
    DirectionPoint = 0x26,

    /// <summary>Route modifier / motion</summary>
    MotionModifier = 0x33,

    /// <summary>Lead block assignment</summary>
    LeadBlockModifier = 0x34,

    /// <summary>Special route type</summary>
    Special = 0x47,

    /// <summary>Route termination marker</summary>
    EndMarker = 0x54,

    /// <summary>QB drop back (with terminator bit)</summary>
    QBDrop = 0x81,

    /// <summary>Short run point</summary>
    ShortRun = 0x92,

    /// <summary>Route termination</summary>
    Terminate = 0x95,

    /// <summary>Generic movement</summary>
    GenericMove = 0x9F,

    /// <summary>QB action point</summary>
    QBAction = 0xA1
}
