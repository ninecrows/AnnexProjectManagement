namespace AnnexPlanning.Core.Model;

public enum Orientation { Horizontal, Vertical }

/// <summary>Named ends of a wall: L/R for horizontal walls, B/T (bottom/top on the plan) for vertical walls.</summary>
public enum WallEnd { L, R, T, B }

/// <summary>Optional hint in Walls.txt saying which way a wall runs away from its first reference.</summary>
public enum WallDirection { Up, Down, Left, Right }

public enum OpeningKind { Door, Window }

/// <summary>Floor items stand on the floor; Wall items hang (upper cabinets).</summary>
public enum MountType { Floor, Wall }

public enum Severity { Info, Warning, Error }
