using AnnexPlanning.Core.Persistence;

namespace AnnexPlanning.Core.Tests;

internal static class TestData
{
    /// <summary>A 10' × 8' room with a 4' partition 36" up the west wall.</summary>
    public const string RectangleRoom = """
        WallThickness: 4"
        Ceiling 8'
        Datum "S"/L
        wall "S" horiz 10' to "W"/B "E"/B
        wall "E" vert 8' to "S"/R "N"/R
        wall "N" horiz 10' to "E"/T "W"/T
        wall "W" vert 8' to "N"/L "S"/L
        wall "P" horiz 4' to "W"/B-36"
        door in "S" @ 2'L 36" x 80"
        window "N" @ 18"R 48"x36" ^ 30"
        """;

    /// <summary>Same quirks as the real Cabinets.json: extra brace level, unquoted keys, a leading zero.</summary>
    public const string Cabinets = """
        {
            "cabinets" : {
            {
                "1":{ "w":36,   "d":24, "h":34.5, "type":"" },
                "7":{ "w":36, "d":36, "h":34.5, "type":"corner", loc:"low" },
                "17":{ "w":029.5, "d":12, "h":30, "type":"" },

                "3x":{ "w":24,   "d":24, "h":36, "type":"corner", loc:"high"  },
                "8x":{ "w":35.5,   "d":12, "h":18, "type":"", loc:"high"  }
            }
            }
        }
        """;

    /// <summary>The folder holding the real Walls.txt and Cabinets.json (the solution folder), if the tests run inside it.</summary>
    public static string? RealProjectFolder => ProjectLoader.FindProjectFolder(AppContext.BaseDirectory);
}
