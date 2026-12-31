using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ship_Game.Data.Serialization;
using Vector3 = SDGraphics.Vector3;

namespace Ship_Game.GameScreens.Scene
{
    [StarDataType]
    public class ObjectSpawnInfo
    {
        #pragma warning disable 649
        /// <summary>
        /// Supported values:
        /// All RoleName's such as "fighter", "corvette", "frigate", "cruiser", "capital", "station", etc..
        /// Asteroids: "asteroid"
        /// SpaceJunk: "spacejunk"
        /// </summary>
        [StarData] public string Type = "fighter";
        /// <summary>
        /// Hull names, one taken at random in place of Type
        /// </summary>
        [StarData] public string[] Hulls;
        /// <summary>
        /// Above 0, a model cut into sections is built section by section, its core first,
        /// each section but the core in this many seconds, each next one touching one already started
        /// </summary>
        [StarData] public float SectionSeconds;
        /// <summary>
        /// The core's seconds; left out, SectionSeconds (4066)
        /// </summary>
        [StarData] public float CoreSeconds;
        /// <summary>
        /// Seconds from one section's start to the next one's, the core's included, so several can be built at once;
        /// left out, SectionSeconds, one after the other (4066)
        /// </summary>
        [StarData] public float SectionGap;
        /// <summary>
        /// Degrees a second it turns about its own up axis
        /// </summary>
        [StarData] public float Spin;
        /// <summary>
        /// Seconds out of sight before it starts, so the objects of one group can follow one another (4094)
        /// </summary>
        [StarData] public float StartDelay;
        [StarData] public float Scale = 0.8f;
        [StarData] public float Speed = 10f;
        [StarData] public Vector3 Position;
        [StarData] public Vector3 Rotation;
        public EmpireData Empire;
        public ISceneShipAI AI;
        public bool DisableJumpSfx;
        public bool ThrusterFlashes;
        #pragma warning restore 649
    }
}
