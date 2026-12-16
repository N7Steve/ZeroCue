# SCUF Envision control protocol

What the bytes mean. ZeroCue started as a replay of iCUE captures, so several commands were sent
without knowing what they did. This page names them and says how sure we are of each one.

**Evidence levels**

- **Seen**: recorded from the user's Envision Pro V2 (controller `1B1C:3A05`, receiver `1B1C:3A08`,
  June 2026 logs) or present in our iCUE captures.
- **OLH**: how [OpenLinkHub](https://github.com/jurkovic-nikola/OpenLinkHub) uses it. Not observed here.
- **Inferred**: deduced; needs a hardware test.

OpenLinkHub is GPL-3 and ZeroCue is Apache-2.0. Protocol facts may be used; **its code must not be copied**.

## Framing

| Direction | Bytes | Notes |
|---|---|---|
| Command | `02 <ch> <opcode> <args…>` | 64 bytes. `ch` 08 = the USB device itself (wired controller, or the receiver), 09 = the controller behind the receiver. |
| ACK | `01 <0 or 1> <opcode> <status> <value…>` | Channel 0 answers 08, channel 1 answers 09. Status 0 is OK; 5 means unsupported property (seen). |
| Event | `03 <ch> <type> …` | Unsolicited, on the control pipe. |
| Input | `06 …` | 16-byte state, on the data pipe. |

Match every ACK by channel and opcode (`ScufAckReader`). Never take the next frame as the answer.

Opcodes: `01` write property, `02` read property, `05` close endpoint, `06` write data, `07` write the
next chunk, `08` read data, `09` begin, `0D` open endpoint, `12` keep-alive.

## Properties (`ScufProperty`)

Read: `02 <ch> 02 <property>`, value from ACK byte 4. Write: `02 <ch> 01 <property> 00 <value>`.

| Property | Meaning | Evidence |
|---|---|---|
| `02` | LED brightness, LE16, 0–1000 | Seen |
| `03` | Operating mode: 1 hardware, 2 software | Seen (reads 1 before, 2 after selecting it) |
| `0B` | Eco mode | Seen |
| `0D`, `0E` | Auto-off enabled; timeout in ms, LE32 | Seen: `0E` read `E0 93 04 00` = 300000 |
| `0F` | Battery in tenths of a percent, LE16 | Seen: `8E 03` = 91.0 % |
| `10` | Charge: 1 charging, 2 discharging, 3 full | 1 and 2 seen; 3 OLH |
| `11`, `12` | VID, PID | Seen: `1B1C`, `3A05` / `3A08` |
| `13` | Firmware: major, minor, patch LE16 | Seen: `00 1C 85 00` = 0.28.133 |
| `36` | Receiver only: radio link, 2 linked, 0 none | 2 seen; 0 OLH |
| `80`, `81`, `7E`, `7F` | Curve preset of left stick, right stick, LT, RT | Writes seen; 2 = linear is inferred (always next to a linear curve; 3 came with a custom one) |
| `7C`, `7D`, `7A`, `7B` | Inner deadzone in percent, same order | Writes seen; meaning OLH |
| `DD`, `DE`, `DB`, `DC` | Outer deadzone in percent, same order | Writes seen; meaning OLH |
| `84`, `85` | Strength of the left and right motor in percent | Writes seen; sides OLH |

## Firmware curves

Endpoint `0D 01 2B`, then `09 01`, `06 01 <len LE16> 00 00 <data>`, `07 01 <rest>`, `05 01 01`.

The data is 59 bytes: `26 00 04`, then four entries of `<index> 06` and six `(x, y)` points in percent,
for left stick, right stick, LT and RT. `AnalogConfiguration` builds it, and a test checks it byte by
byte against the capture.

Until format 4 of the profiles, ZeroCue rewrote the captured values on every connection and every 45 s,
believing it was a "G5 fake mapping": stick curve 20→35, 40→45, 60→55, 80→70, and deadzones 8 / 13 %.
The app's own deadzone and curve came on top. It now writes a linear response (`AnalogConfiguration.Neutral`)
and does all the shaping itself. The small outer margins (5 % sticks, 2 % triggers) only make sure that
the full value can be reached.

The `06` input state is already shaped by the firmware (**seen**, 2026-12-16). With the captured
deadzones a resting stick read exactly 0. As soon as the neutral configuration was written, the same resting
sticks started changing about 200 times per second: sensor noise the firmware had been hiding. The app's
deadzone now removes it, and the output of the virtual pad stayed still.

## Button mask and events

`0D 01 02`, `06 01 20 00 00 00 <32 bytes>`, `05 01 01`. One byte per button: 1 = the firmware handles it,
0 = it only reports it. Masking index 30 is what stops G5 from toggling eco mode.

Button event: `03 <ch> 02 <LE32 mask>`.

| Bits | Buttons |
|---|---|
| 1–4 | D-pad up, down, left, right |
| 5–8 | A, X, Y, B |
| 9–12 | LB, RB, LT, RT |
| 13, 14 | L3, R3 |
| 16, 17 | View, Menu (names from OLH: LOCK, MENU) |
| 18–21 | Paddles R5, R4, L4, L5 |
| 22, 23 | SAX left, right |
| 24 | Power |
| 26–30 | G1–G5 |
| 31 | Profile |

X, LB, R3, L4 and G2–G5 were seen in these positions, and the wired mapping of the paddles, SAX and G-keys
already used them; the rest is OLH.

Other events: `03 <ch> 0A 00 <LT LE16> <RT LE16>` triggers, 0–1023 (seen); `03 <ch> 01 <property> 00 <value>`
property change, for `0F`, `10` and `36` (OLH).

## D-pad hat

High nibble of input byte 11: 0 up, 2 right, 4 down, 6 left, 8 released (seen). 1, 3, 5 and 7 are the
diagonals, as in any standard HID hat (inferred). `DPadHat` decodes it.

## LEDs

Open `0D 00 01` once, then `06 00 1B 00 00 00` + 9 red, 9 green and 9 blue values. Effects are rendered on the
PC. The physical order of the nine LEDs is unknown, so the rainbow wave may not run in a straight line.

## V1 devices (`2E95`)

OLH drives V1 and V2 with the same commands, offsets and masks; only the IDs differ. This supports
treating V1 as the same protocol, but ZeroCue has never been tested with one.

## To confirm with hardware

1. Connect, move each stick slowly to half travel: the Sticks page should show about 50 % input.
2. Push each stick fully in all directions: input must reach 100 %.
3. Press the four D-pad diagonals.
4. Battery shown against iCUE, and the state while the cable charges it.
5. Turn the controller off: the log should show `Radio link state=0x00: handshake skipped`. Turn it on:
   it should connect as fast as before.
6. Auto-off at 5 minutes. The 2–5 s keep-alive might keep the controller awake.
7. Which LED is which, with the wave effect.
