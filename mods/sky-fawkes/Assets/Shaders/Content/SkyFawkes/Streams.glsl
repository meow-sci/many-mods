#ifndef SKY_FAWKES_STREAMS_GLSL
#define SKY_FAWKES_STREAMS_GLSL

// Sky Fawkes - how the paths of the streamers are stored (GasStreams.comp writes them, Streamer.vert reads them).

// Sync with LookTuning.StreamPoints.
const uint STREAM_POINTS = 24u;

// Cells between two places of a path, for a box of this length: the path is as long as the box.
float StreamSpacing(int boxLength) { return float(boxLength) / float(STREAM_POINTS - 1u); }

#endif
