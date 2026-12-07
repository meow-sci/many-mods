#pragma once
/* <purrtty.h> - purrTTY vehicle-parts services for kFS.
   Generated from purrTTY's service catalogue; do not edit.
   Every function is a kFS service (SYSCALL 0x5000-0x50FF) provided by the
   purrTTY mod: an image that calls one does not load without it. Indices are 0-based,
   per vehicle, and frozen when a run starts - load and start, reset, stop and start -
   until x_parts_rescan. Where there is no part (an index out of range, a part that has
   left) every property reads 0, which for some properties is also a real value: check
   the PRESENT property first. Writes are applied at the next frame boundary: read a
   value back no earlier than the next tick. */
#include <kfs.h>

/* x_parts_info: selectors of x_parts_info */
#define X_PARTS_GENERATION 0
#define X_PARTS_DIRTY 1
#define X_PARTS_LIGHTS 2
#define X_PARTS_DEPLOYABLES 3
#define X_PARTS_ACTUATORS 4

/* x_part_kind: part kinds of x_parts_describe */
#define X_KIND_ALL 0
#define X_KIND_LIGHT 1
#define X_KIND_DEPLOYABLE 2
#define X_KIND_ACTUATOR 3

/* x_light_prop: light properties: integers 0..15 (x_light_geti), floats 16 and up (x_light_getf) */
#define X_LIGHT_PRESENT 0
#define X_LIGHT_HAS_SWITCH 1
#define X_LIGHT_ON 2
#define X_LIGHT_LIT 3
#define X_LIGHT_TYPE 4
#define X_LIGHT_PART_ID 5
#define X_LIGHT_SWITCH_GROUP 6
#define X_LIGHT_OVERRIDDEN 7
#define X_LIGHT_INTENSITY 16
#define X_LIGHT_RANGE_M 17
#define X_LIGHT_COLOR_R 18
#define X_LIGHT_COLOR_G 19
#define X_LIGHT_COLOR_B 20
#define X_LIGHT_INNER_RAD 21
#define X_LIGHT_OUTER_RAD 22
#define X_LIGHT_STOCK_INTENSITY 23

/* x_deploy_prop: deployable properties: integers 0..15 (x_deploy_geti), floats 16 and up (x_deploy_getf); position and target are 0..1 of the travel */
#define X_DEPLOY_PRESENT 0
#define X_DEPLOY_STATE 1
#define X_DEPLOY_COMMANDED 2
#define X_DEPLOY_MOVING 3
#define X_DEPLOY_PART_ID 4
#define X_DEPLOY_LINKS 5
#define X_DEPLOY_POSITION 16
#define X_DEPLOY_TARGET 17
#define X_DEPLOY_DURATION_S 18

/* x_actuator_prop: actuator properties: integers 0..15 (x_actuator_geti), floats 16 and up (x_actuator_getf); position and target are 0..1 of the travel */
#define X_ACTUATOR_PRESENT 0
#define X_ACTUATOR_MOVING 1
#define X_ACTUATOR_PART_ID 2
#define X_ACTUATOR_LINKS 3
#define X_ACTUATOR_POSITION 16
#define X_ACTUATOR_TARGET 17
#define X_ACTUATOR_DURATION_S 18

/* constants: values of X_DEPLOY_STATE: X_STATE_NONE (0) where there is no part; X_STATE_BROKEN is never produced in this game build */
#define X_STATE_NONE 0
#define X_STATE_DEPLOYED 1
#define X_STATE_RETRACTED 2
#define X_STATE_DEPLOYING 3
#define X_STATE_RETRACTING 4
#define X_STATE_BROKEN 5

/* constants: values of X_LIGHT_TYPE */
#define X_LIGHT_TYPE_SPOT 0
#define X_LIGHT_TYPE_POINT 1

/* x_pty_prop: PTY properties of x_pty_geti; X_PTY_FLAGS and X_PTY_SIZE (cols << 16 | rows) are also settable with x_pty_seti */
#define X_PTY_ID 0
#define X_PTY_COLS 1
#define X_PTY_ROWS 2
#define X_PTY_VIEWS 3
#define X_PTY_FOCUSED 4
#define X_PTY_IN_AVAIL 5
#define X_PTY_OUT_FREE 6
#define X_PTY_FLAGS 7
#define X_PTY_SIZE 8

/* constants: flags of x_pty_open */
#define X_PTY_CREATE 1

/* constants: bits of x_pty_poll: IN and OUT are levels, WINCH, INT and VIEW are edges that clear when returned, HUP means the PTY was deleted */
#define X_POLLIN 1
#define X_POLLOUT 2
#define X_POLLWINCH 4
#define X_POLLINT 8
#define X_POLLVIEW 16
#define X_POLLHUP 32

/* constants: line-discipline flags of X_PTY_FLAGS: ONLCR (on by default) turns an output newline into CR LF, ISIG turns Ctrl+C into X_POLLINT; ICANON and ECHO are accepted but not implemented */
#define X_ONLCR 1
#define X_ISIG 2
#define X_ICANON 4
#define X_ECHO 8

/* constants: error numbers the PTY services return negated, as in: if (n < 0 && n == -X_EBADF) */
#define X_ENOENT 2
#define X_EIO 5
#define X_EBADF 9
#define X_EFAULT 14
#define X_EINVAL 22
#define X_EMFILE 24
#define X_ENOTTY 25

/* x_parts_info - Reads a vehicle-wide parts figure: the list generation, the dirty flag or a part
   count.
   what: an X_PARTS_* selector.
   Returns the selected figure.
   X_PARTS_GENERATION changes each time the part lists are rebuilt (each run, x_parts_rescan).
   X_PARTS_DIRTY is 1 when the vehicle's module counts differ from the frozen lists, a hint to
   rescan. X_PARTS_LIGHTS, X_PARTS_DEPLOYABLES and X_PARTS_ACTUATORS are the list lengths.
   Service 0x5000 SVC_X_PARTS_INFO, cost class Light. */
uint32_t x_parts_info(uint32_t what);

/* x_parts_rescan - Rebuilds the vehicle's part lists; indices may change and X_PARTS_GENERATION
   changes.
   Lists are frozen when a run starts and change only here, never spontaneously. Commands issued
   before the rescan still reach the part they named. The rebuild happens at the next frame
   boundary, once however many rescans a tick issues: poll X_PARTS_GENERATION.
   Service 0x5001 SVC_X_PARTS_RESCAN, cost class Medium. */
void x_parts_rescan(void);

/* x_parts_describe - Writes the index table of one part kind, or of all kinds, to the program log.
   kind: an X_KIND_* value.
   Shows which index is which part. The table is written when the calling tick ends; a second call
   within the same second of computer time is rejected.
   Rejected (program log, sys.rejected_requests) when: more than one table per second.
   Service 0x5002 SVC_X_PARTS_DESCRIBE, cost class Medium. */
void x_parts_describe(uint32_t kind);

/* x_light_count - Number of lights on the vehicle; indices are 0 to count-1.
   Returns the number of lights.
   Every light emitter of the vehicle, interior fill lights included, ranked by module instance id
   (the order the game created them in) in the list frozen when the run started.
   Service 0x5010 SVC_X_LIGHT_COUNT, cost class Light. */
uint32_t x_light_count(void);

/* x_light_geti - Reads an integer property of a light; 0 for an index out of range.
   light: light index.
   prop: an X_LIGHT_* integer property, X_LIGHT_PRESENT to X_LIGHT_OVERRIDDEN.
   Returns the property value.
   Never rejects the index: an index out of range, or a part that has left the vehicle, reads 0, so
   the PRESENT property can be used to probe. Check PRESENT before trusting another property: 0 is
   also a real value of some (a spot light's TYPE, a SWITCH_GROUP of light 0); X_DEPLOY_STATE reads
   X_STATE_NONE. A selector of the other getter is rejected by the VM at issue time. X_LIGHT_LIT is
   1 while the light is switched on and powered (an interior fill light or a light without a
   switch: always), whatever the camera shows: an interior fill light is not drawn in the IVA view
   but still reads 1.
   Service 0x5011 SVC_X_LIGHT_GETI, cost class Light. */
uint32_t x_light_geti(uint32_t light, uint32_t prop);

/* x_light_getf - Reads a float property of a light; 0 for an index out of range.
   light: light index.
   prop: an X_LIGHT_* float property, X_LIGHT_INTENSITY to X_LIGHT_STOCK_INTENSITY.
   Returns the property value.
   Never rejects the index: an index out of range, or a part that has left the vehicle, reads 0, so
   the PRESENT property can be used to probe. Check PRESENT before trusting another property: 0 is
   also a real value of some (a spot light's TYPE, a SWITCH_GROUP of light 0); X_DEPLOY_STATE reads
   X_STATE_NONE. A selector of the other getter is rejected by the VM at issue time.
   Service 0x5012 SVC_X_LIGHT_GETF, cost class Light. */
float x_light_getf(uint32_t light, uint32_t prop);

/* x_light_set_on - Switches a light's part on or off; every light on the same switch follows.
   light: light index.
   on: 0 switches off, anything else on.
   On and off are per part: emitters sharing a part switch together (see X_LIGHT_SWITCH_GROUP). A
   light without a switch (X_LIGHT_HAS_SWITCH 0) is rejected. X_LIGHT_ON reads the new state from
   the next frame on. X_LIGHT_LIT follows a switch-off at the same time, but a switch-on one frame
   later, because it also needs the switched-on-and-powered state that the game's physics step
   commits.
   Rejected (program log, sys.rejected_requests) when: light index out of range or departed; light
   has no switch.
   Service 0x5013 SVC_X_LIGHT_SET_ON, cost class Light. */
void x_light_set_on(uint32_t light, uint32_t on);

/* x_light_set_color - Overrides a light's emission colour (red, green, blue, each component
   clamped to 0..1).
   light: light index.
   rgb: red, green, blue, each component clamped to 0..1.
   The first appearance write gives this light a private copy of its template, so other lights of
   the same part type are unaffected. The override lasts until x_light_reset, a reload or the
   part's destruction, and is not saved; it outlives the program: purr lights reset in the game
   console restores the stock look. The components are given to the game's light colour as they
   are, unconverted; the colour space is the game's own and has not been verified.
   Rejected (program log, sys.rejected_requests) when: light index out of range or departed.
   Service 0x5014 SVC_X_LIGHT_SET_COLOR, cost class Light. */
void x_light_set_color(uint32_t light, vec3 rgb);

/* x_light_set_cone - Overrides a spot light's cone half-angles, in radians; ignored for point
   lights.
   light: light index.
   inner_rad: inner cone half-angle in radians, clamped to 0..outer_rad.
   outer_rad: outer cone half-angle in radians, clamped to 1e-5..1.5697963.
   The first appearance write gives this light a private copy of its template, so other lights of
   the same part type are unaffected. The override lasts until x_light_reset, a reload or the
   part's destruction, and is not saved; it outlives the program: purr lights reset in the game
   console restores the stock look.
   Rejected (program log, sys.rejected_requests) when: light index out of range or departed.
   Service 0x5015 SVC_X_LIGHT_SET_CONE, cost class Light. */
void x_light_set_cone(uint32_t light, float inner_rad, float outer_rad);

/* x_light_set_intensity - Overrides a light's intensity (0 to 1e6).
   light: light index.
   intensity: unitless, >= 0, clamped to at most 1e6 (stock parts use 0.05..50).
   The first appearance write gives this light a private copy of its template, so other lights of
   the same part type are unaffected. The override lasts until x_light_reset, a reload or the
   part's destruction, and is not saved; it outlives the program: purr lights reset in the game
   console restores the stock look. X_LIGHT_STOCK_INTENSITY is the authored value to scale from.
   Rejected (program log, sys.rejected_requests) when: light index out of range or departed.
   Service 0x5016 SVC_X_LIGHT_SET_INTENSITY, cost class Light. */
void x_light_set_intensity(uint32_t light, float intensity);

/* x_light_set_range - Overrides a light's range in metres (0 to 1e6).
   light: light index.
   range_m: range in metres, >= 0, clamped to at most 1e6.
   The first appearance write gives this light a private copy of its template, so other lights of
   the same part type are unaffected. The override lasts until x_light_reset, a reload or the
   part's destruction, and is not saved; it outlives the program: purr lights reset in the game
   console restores the stock look.
   Rejected (program log, sys.rejected_requests) when: light index out of range or departed.
   Service 0x5017 SVC_X_LIGHT_SET_RANGE, cost class Light. */
void x_light_set_range(uint32_t light, float range_m);

/* x_light_reset - Restores a light's stock colour, cone, intensity and range (not its on/off
   state).
   light: light index.
   Undoes every appearance override of this light; X_LIGHT_OVERRIDDEN reads 0 afterwards.
   Rejected (program log, sys.rejected_requests) when: light index out of range or departed.
   Service 0x5018 SVC_X_LIGHT_RESET, cost class Light. */
void x_light_reset(uint32_t light);

/* x_lights_set_all - Switches every light that has a switch on or off, like the game's lights key.
   on: 0 switches off, anything else on.
   Lights without a switch are left alone.
   Service 0x5019 SVC_X_LIGHTS_SET_ALL, cost class Light. */
void x_lights_set_all(uint32_t on);

/* x_deploy_count - Number of deployables (parts the game shows with Deploy and Retract).
   Returns the number of deployables.
   Animations with Deploy / Retract buttons and a duration above zero, ranked by module instance id
   in the list frozen when the run started.
   Service 0x5020 SVC_X_DEPLOY_COUNT, cost class Light. */
uint32_t x_deploy_count(void);

/* x_deploy_geti - Reads an integer property of a deployable; 0 for an index out of range.
   index: deployable index.
   prop: an X_DEPLOY_* integer property, X_DEPLOY_PRESENT to X_DEPLOY_LINKS.
   Returns the property value.
   Never rejects the index: an index out of range, or a part that has left the vehicle, reads 0, so
   the PRESENT property can be used to probe. Check PRESENT before trusting another property: 0 is
   also a real value of some (a spot light's TYPE, a SWITCH_GROUP of light 0); X_DEPLOY_STATE reads
   X_STATE_NONE. A selector of the other getter is rejected by the VM at issue time.
   Service 0x5021 SVC_X_DEPLOY_GETI, cost class Light. */
uint32_t x_deploy_geti(uint32_t index, uint32_t prop);

/* x_deploy_getf - Reads a float property of a deployable; 0 for an index out of range.
   index: deployable index.
   prop: an X_DEPLOY_* float property, X_DEPLOY_POSITION to X_DEPLOY_DURATION_S.
   Returns the property value.
   Never rejects the index: an index out of range, or a part that has left the vehicle, reads 0, so
   the PRESENT property can be used to probe. Check PRESENT before trusting another property: 0 is
   also a real value of some (a spot light's TYPE, a SWITCH_GROUP of light 0); X_DEPLOY_STATE reads
   X_STATE_NONE. A selector of the other getter is rejected by the VM at issue time.
   Service 0x5022 SVC_X_DEPLOY_GETF, cost class Light. */
float x_deploy_getf(uint32_t index, uint32_t prop);

/* x_deploy_set - Deploys (1) or retracts (0) a deployable.
   index: deployable index.
   deployed: 0 retracts, anything else deploys.
   The animation moves at its authored rate: poll X_DEPLOY_STATE or X_DEPLOY_POSITION.
   X_DEPLOY_TARGET reads the new goal from the next frame on; the position and state change from
   the frame after it.
   Rejected (program log, sys.rejected_requests) when: deployable index out of range or departed.
   Service 0x5023 SVC_X_DEPLOY_SET, cost class Light. */
void x_deploy_set(uint32_t index, uint32_t deployed);

/* x_deploy_toggle - Flips a deployable's commanded state; valid mid-travel.
   index: deployable index.
   The animation reverses from where it is.
   Rejected (program log, sys.rejected_requests) when: deployable index out of range or departed.
   Service 0x5024 SVC_X_DEPLOY_TOGGLE, cost class Light. */
void x_deploy_toggle(uint32_t index);

/* x_actuator_count - Number of actuators (parts the game shows with a 0..1 slider).
   Returns the number of actuators.
   Animations without Deploy / Retract buttons, ranked by module instance id in the list frozen
   when the run started.
   Service 0x5030 SVC_X_ACTUATOR_COUNT, cost class Light. */
uint32_t x_actuator_count(void);

/* x_actuator_geti - Reads an integer property of an actuator; 0 for an index out of range.
   index: actuator index.
   prop: an X_ACTUATOR_* integer property, X_ACTUATOR_PRESENT to X_ACTUATOR_LINKS.
   Returns the property value.
   Never rejects the index: an index out of range, or a part that has left the vehicle, reads 0, so
   the PRESENT property can be used to probe. Check PRESENT before trusting another property: 0 is
   also a real value of some (a spot light's TYPE, a SWITCH_GROUP of light 0); X_DEPLOY_STATE reads
   X_STATE_NONE. A selector of the other getter is rejected by the VM at issue time.
   Service 0x5031 SVC_X_ACTUATOR_GETI, cost class Light. */
uint32_t x_actuator_geti(uint32_t index, uint32_t prop);

/* x_actuator_getf - Reads a float property of an actuator; 0 for an index out of range.
   index: actuator index.
   prop: an X_ACTUATOR_* float property, X_ACTUATOR_POSITION to X_ACTUATOR_DURATION_S.
   Returns the property value.
   Never rejects the index: an index out of range, or a part that has left the vehicle, reads 0, so
   the PRESENT property can be used to probe. Check PRESENT before trusting another property: 0 is
   also a real value of some (a spot light's TYPE, a SWITCH_GROUP of light 0); X_DEPLOY_STATE reads
   X_STATE_NONE. A selector of the other getter is rejected by the VM at issue time.
   Service 0x5032 SVC_X_ACTUATOR_GETF, cost class Light. */
float x_actuator_getf(uint32_t index, uint32_t prop);

/* x_actuator_set - Drives an actuator toward a position, 0..1 of its travel.
   index: actuator index.
   value: target position, 0..1 of the travel (clamped).
   The part moves at its authored rate; poll X_ACTUATOR_POSITION, which changes from the second
   frame after the call (X_ACTUATOR_TARGET from the next). A program that changes the target every
   tick keeps the part moving and the vehicle off rails.
   Rejected (program log, sys.rejected_requests) when: actuator index out of range or departed.
   Service 0x5033 SVC_X_ACTUATOR_SET, cost class Light. */
void x_actuator_set(uint32_t index, float value);

/* x_pty_open - Opens PTY n and returns a descriptor (3 and up) for the other x_pty_ calls.
   pty: the PTY number, 1..255.
   flags: 0, or X_PTY_CREATE to create the PTY when it does not exist.
   Returns a descriptor, or -X_ENOENT (no such PTY), -X_EINVAL (bad number or flags), -X_EMFILE
   (too many open).
   Descriptors 0, 1 and 2 are the computer's controlling PTY (stdin, stdout, stderr), bound by the
   player with purr kfs tty n; they need no open. Every descriptor closes when the run ends; the
   PTY itself lives on. At most 8 descriptors per computer.
   Service 0x5040 SVC_X_PTY_OPEN, cost class Light. */
int32_t x_pty_open(uint32_t pty, uint32_t flags);

/* x_pty_close - Closes a descriptor.
   fd: a descriptor.
   Returns 0, or -X_EBADF.
   When the last descriptor on a PTY closes, the PTY hangs up: waiting input is discarded and its
   screens show no program. Closing 0, 1 or 2 detaches that standard descriptor for the rest of the
   run.
   Service 0x5041 SVC_X_PTY_CLOSE, cost class Light. */
int32_t x_pty_close(uint32_t fd);

/* x_pty_write - Writes bytes, escape sequences included, to a PTY's screens; returns how many were
   taken.
   fd: a descriptor; 1 is stdout, 2 is stderr.
   buf: the bytes to write.
   len: how many bytes, at most 1024 per call.
   Returns the bytes taken (0..len), or -X_EBADF, -X_EFAULT (buf outside RAM), -X_ENOTTY (no
   controlling PTY), -X_EIO (PTY deleted).
   The bytes are queued at once (64 KiB of room) and drawn by every screen attached to the PTY. A
   full queue gives a short write: write the rest later. With X_ONLCR set, each newline reaches the
   screens as CR LF.
   Service 0x5042 SVC_X_PTY_WRITE, cost class Medium. */
int32_t x_pty_write(uint32_t fd, const void *buf, uint32_t len);

/* x_pty_read - Reads waiting input (keys, mouse reports, terminal replies) from a PTY; never
   waits.
   fd: a descriptor; 0 is stdin.
   buf: where to put the bytes.
   cap: room in buf, at most 1024 per call.
   Returns the bytes copied (0 when nothing waits), or -X_EBADF, -X_EFAULT, -X_ENOTTY, -X_EIO.
   Input is what the focused screen sends, encoded as a terminal sends it: keys as bytes and escape
   sequences, mouse clicks as SGR reports once the program enables mouse tracking (ESC [ ? 1000 h
   and ESC [ ? 1006 h). Returns 0 when nothing is waiting.
   Service 0x5043 SVC_X_PTY_READ, cost class Medium. */
int32_t x_pty_read(uint32_t fd, void *buf, uint32_t cap);

/* x_pty_poll - Returns the X_POLL bits of a descriptor: input waiting, room to write, and events
   since the last poll.
   fd: a descriptor.
   Returns the poll bits.
   X_POLLIN and X_POLLOUT are levels. X_POLLWINCH (size changed), X_POLLINT (Ctrl+C with X_ISIG)
   and X_POLLVIEW (a screen attached, detached or changed focus) clear when returned. X_POLLHUP:
   the PTY was deleted. A bad descriptor polls 0.
   Service 0x5044 SVC_X_PTY_POLL, cost class Light. */
uint32_t x_pty_poll(uint32_t fd);

/* x_pty_geti - Reads a property of a descriptor's PTY: its number, size, screens, focus, queue
   levels or flags.
   fd: a descriptor.
   prop: an X_PTY_ property.
   Returns the property value.
   A bad descriptor reads 0.
   Service 0x5045 SVC_X_PTY_GETI, cost class Light. */
uint32_t x_pty_geti(uint32_t fd, uint32_t prop);

/* x_pty_seti - Sets a PTY's line-discipline flags, or its size when its size policy is program.
   fd: a descriptor.
   prop: X_PTY_FLAGS or X_PTY_SIZE.
   value: the flags, or cols << 16 | rows.
   Returns 0, or -X_EBADF, -X_EINVAL (unknown flag, size out of range or fixed policy), -X_EIO.
   X_PTY_SIZE accepts 8..400 columns and 2..200 rows and raises X_POLLWINCH; a PTY made with the
   fixed policy (the default) keeps the size the player gave it.
   Service 0x5046 SVC_X_PTY_SETI, cost class Light. */
int32_t x_pty_seti(uint32_t fd, uint32_t prop, uint32_t value);
