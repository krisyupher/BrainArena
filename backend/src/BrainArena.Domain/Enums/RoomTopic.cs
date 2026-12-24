namespace BrainArena.Domain.Enums;

public enum RoomTopic
{
    Math = 0,
    Geography = 1,
    Chemistry = 2,
    /// <summary>Shown as "Cultura general"; the stored name stays so existing rooms and questions keep working.</summary>
    IcfesGeneral = 3,
    /// <summary>For rooms and tournaments only: questions from every topic. A question always has its own topic.</summary>
    All = 4
}
