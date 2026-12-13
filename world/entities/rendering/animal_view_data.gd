extends RefCounted

# Packed snapshot values from AnimalRenderState.cs. Pose indexes the flying clips.
enum GroundAction { IDLE, ROAM, GRAZE, REST, FLEE, HUNT, PRODUCE }
enum HuntStage { NONE, STALK, CHARGE, ATTACK, FEED }
enum FlightPose { IDLE, FEED, REST, TAKEOFF, FLY, LAND }

const YOUNG := 1
const FEEDING_OR_PERCHED := 2
