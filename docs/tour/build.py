"""Builds sds-studio-tour.html from template.html, scenes below, and the cleaned images in img/."""
import base64, json, os, re

HERE = os.path.dirname(os.path.abspath(__file__))
CROPMAP = json.load(open(os.path.join(HERE, 'cropmap.json')))
ORIG_SIZE = {}  # filled lazily from the repo originals


def orig_size(name):
    if name not in ORIG_SIZE:
        from PIL import Image
        ORIG_SIZE[name] = Image.open(os.path.join(HERE, '..', 'internal', 'screenshots', f'{name}.png')).size
    return ORIG_SIZE[name]


def conv(name, x, y):
    """Coordinates were read off a grid of the first (un-trimmed) render for some images;
    map them onto the final crop."""
    if name not in CROPMAP:
        return x, y
    old, new = CROPMAP[name]
    if old == new:
        return x, y
    ox = old[0] + x / 100 * (old[2] - old[0]); oy = old[1] + y / 100 * (old[3] - old[1])
    return (round((ox - new[0]) / (new[2] - new[0]) * 100, 2), round((oy - new[1]) / (new[3] - new[1]) * 100, 2))


def S(at, cap, img=None, r=None, c=None, click=False, f=None, dia=None, tap=False, extra=None):
    st = {'at': at, 'cap': cap}
    if img:
        st['img'] = img
    if r:
        if isinstance(r, str):
            st['r'] = r
        else:
            x0, y0 = conv(img, r[0], r[1]); x1, y1 = conv(img, r[2], r[3])
            st['r'] = [x0, y0, x1, y1]
    if c:
        st['c'] = c if isinstance(c, str) else list(conv(img, *c))
    if click:
        st['click'] = True
    if f:
        fx, fy = conv(img, f[0], f[1]); st['f'] = [fx, fy, f[2]]
    if dia:
        st['dia'] = dia
    if tap:
        st['tap'] = True
    if extra:
        st.update(extra)
    return st


UNTESTED = 'Not yet tested on a real radio'

SCENES = [
 dict(id='overview', title='Overview', dur=18, kind='dia', dia='overview', steps=[
   S(0, 'SDS Studio programs and controls the Uniden SDS100 and SDS200, and only those two. It runs on Windows, macOS, Linux and the Raspberry Pi.'),
   S(4.5, 'The microSD card holds the programming. Plug the card into a reader, or set the scanner to Mass Storage, then open it, edit it and save it back.'),
   S(9, 'Live control runs over USB serial on both radios. The SDS200 also connects over your network: control on UDP port 50536, audio over RTSP.'),
   S(13.5, 'One engine, three programs: the desktop app, the sds command line, and a headless station server with a web remote for your phone.'),
 ]),
 dict(id='program', title='Program tab', dur=26, kind='shot', steps=[
   S(0, 'On the Program tab, click Open SD card… and pick the card or its BCDx36HP folder. The status line names the model and counts the lists.',
     img='program-editing', r=[1, 7.5, 11, 12.5], c=[6, 10], click=True),
   S(3.5, 'Pick a favorites list on the left, then a department under Systems and departments. Sample County is conventional; Sample P25 is trunked.',
     img='program-editing', r=[19, 30, 43.7, 34.2], c=[27, 32], click=True),
   S(7, 'Channels / talkgroups lists what is in Fire. Selecting Fire Dispatch opens the channel editor: Name, Freq / TGID, Mode, Tone / NAC, Service, Delay, Number tag.',
     img='program-editing', r=[44, 71.5, 99.6, 96.2], c=[62, 32], click=True),
   S(11, 'Validate checks the list against Uniden\'s rules. Errors block saving and show in red; warnings never block.',
     img='program-editing', r=[11, 7.6, 17.2, 12.4], c=[14, 10], click=True),
   S(14, 'Save to card turns blue once something changed. It saves every changed list at once.',
     img='bulk-edit', r=[17.2, 7.6, 25, 12.4], c=[21, 10], click=True),
   S(16, 'Step 1: before the first write, SDS Studio copies favorites_lists into SdsStudio_backups, beside BCDx36HP and never inside favorites_lists.', dia='save'),
   S(19.5, 'Step 2: only the lines you changed are rewritten. Everything else, even parts SDS Studio does not understand, goes back byte for byte.', dia='save'),
   S(23, 'Step 3: app_data.cfg is deleted, as Uniden\'s specification requires. The scanner rebuilds it the next time it starts.', dia='save'),
 ]),
 dict(id='editing', title='Editing tools', dur=25.5, kind='shot', steps=[
   S(0, 'Ctrl-click or Shift-click to select several. With Ham and Sample P25 selected, all five of their channels and talkgroups show in one list.',
     img='bulk-edit', r=[19, 33.5, 43.7, 42.2], c=[30, 40], click=True),
   S(4, 'Two or more selected opens Bulk Edit. Pick a Setting, type a New value, then click Apply to selection.',
     img='bulk-edit', r=[87.8, 71.4, 98.6, 75.2], c=[93, 73.3], click=True, f=[75, 75, 1.7]),
   S(8, 'The result lists Changed, Already set and Skipped rows. Talkgroups have no Modulation, so they are skipped. One apply is one Undo step.',
     img='bulk-edit', r=[44.6, 78.5, 99, 95.6]),
   S(11.5, 'The second toolbar row has Undo, Redo, Cut, Copy, Paste, Sort ▾, Number tags ▾, Avoid and Unavoid. Clipboard: shows what you copied.',
     img='bulk-edit', r=[1, 15, 83, 19.4], c=[17.4, 17.2], click=True),
   S(15.5, 'The Quick Keys tab plans keys 0 to 99 on a 10 × 10 grid. Blue keys are in use; a red key means two items share it.',
     img='quick-key-planner', r=[44, 20.6, 58.4, 24.8], c=[54.5, 22.6], click=True),
   S(19, 'Click a key to see what uses it, then move the item, take the Next free key, or Turn key off.',
     img='quick-key-planner', r=[49.6, 33.6, 60, 38.6], c=[52, 36], click=True),
   S(22, 'Give each a free key numbers the items selected in the tree. Sort ▾ and Number tags ▾ → Renumber tidy whole departments and systems.',
     img='quick-key-planner', r=[69.2, 87.6, 81.4, 92.4], c=[75, 90], click=True),
 ]),
 dict(id='unsaved', title='Unsaved changes', dur=18, kind='shot', steps=[
   S(0, 'Opening another card, restoring a backup or closing SDS Studio while a list is unsaved opens the Unsaved changes window.',
     img='program-editing', r=[1, 7.5, 11, 12.5], c=[6, 10], click=True),
   S(4, 'Save (Enter) runs the normal Save to card, backup first, then carries on.', img='program-editing', r='#dlgSave', c='#dlgSave', f=[60, 50, 1.6]),
   S(7.5, 'Don\'t save throws the changes away and carries on. The card keeps what was last saved.', img='program-editing', r='#dlgDont', c='#dlgDont', f=[60, 50, 1.6]),
   S(11, 'Cancel (Esc, or closing the window) takes you back with nothing lost.', img='program-editing', r='#dlgCancel', c='#dlgCancel', click=True, f=[60, 50, 1.6]),
   S(14.5, 'The status line confirms it. This prompt covers favorites lists and f_list.cfg; Scanner Settings has its own Save to card.',
     img='program-editing', r='#dlgStatus'),
 ]),
 dict(id='copy', title='Copy to another card', dur=24, kind='shot', tag=UNTESTED + ': lists written by one model loaded into the other', steps=[
   S(0, 'Copy to another card… keeps one set of lists on both radios. Copy from is the open card (an SDS100 here); Copy to is the other radio\'s card.',
     img='copy-to-card-preview', r=[1, 10.5, 99, 26.6]),
   S(4, 'Only favorites lists copy by default. Custom searches, fire tone-outs and Close Call settings copy only when you turn them ON.',
     img='copy-to-card-preview', r=[12.6, 28.6, 88.6, 41.6]),
   S(7.5, 'Before anything is written, What will change on the target card previews each list as Add, Update, Remove, Unchanged or Keep. Show the changes lists the lines.',
     img='copy-to-card-preview', r=[1.5, 43, 98.5, 85.6], f=[55, 62, 1.25]),
   S(11, 'Apply writes it.', img='copy-to-card-preview', r=[1.3, 91.4, 7.6, 95], c=[4.4, 93.1], click=True),
   S(13, 'The target card is backed up first. Then the list files are copied byte for byte and f_list.cfg is updated.', dia='sync'),
   S(16.5, 'Each radio keeps its own profile.cfg: volume, squelch, backlight, battery, location and display. app_data.cfg on the target is deleted.', dia='sync'),
   S(20, 'The Report names the backup folder. To undo, open the target card on the Program tab and press Backups….',
     img='copy-to-card-report', r=[1.3, 82.8, 98.8, 98.6]),
 ]),
 dict(id='backups', title='Backups and restore', dur=18.5, kind='shot', steps=[
   S(0, 'Backups… lists every backup SDS Studio made of this card, newest first: favorites lists, scanner settings (profile.cfg) or discovery sessions.',
     img='backups-compare', r=[1, 18.6, 39.6, 28.2]),
   S(4, 'Compared with the card now marks each list Same, Changed, Only in backup or Only on card, and says what restoring would do.',
     img='backups-compare', r=[40.6, 16, 99, 45.2]),
   S(7.5, 'Restore this backup puts everything back. Restore just this list puts back one list.',
     img='backups-compare', r=[16.8, 90.8, 31.8, 95.2], c=[24.4, 93], click=True),
   S(10.5, 'A Restore …? question comes up first. Cancel is the default, so pressing Enter cancels.',
     img='backups-restore-confirm', r=[30.6, 39.6, 68.4, 59.4], c=[59.4, 55.6], click=True, f=[50, 50, 1.5]),
   S(14, 'SDS Studio makes a safety backup of the card as it is, restores, and deletes app_data.cfg. Restore that safety backup to undo it.',
     img='backups-restore-report', r=[1, 87.6, 99, 99.6]),
 ]),
 dict(id='database', title='Database tab', dur=25, kind='shot', steps=[
   S(0, 'The Database tab reads the HomePatrol database on the card. Its freshness line shows model, firmware, ZIP and City table versions and the database\'s age.',
     img='database-zip-search', r=[0.4, 10, 46.2, 13.6]),
   S(3.5, 'Older than the age set in Preferences (30 days by default), the line turns amber. Update it with Uniden Sentinel; SDS Studio can\'t download it.',
     img='database-header-freshness', r=[0.2, 44, 81, 88], f=[40, 60, 1.7]),
   S(7, 'On State / county, pick a State and a County. Statewide systems: included brings in systems that cover the whole state.',
     img='database', r=[1.2, 20, 24.6, 39], c=[13, 31], click=True),
   S(10.5, 'Results lists systems with their departments and sites. Whole system takes everything; Pick takes one department or site.',
     img='database', r=[57.4, 50.6, 67.6, 66.4], c=[63.5, 52.4], click=True, f=[45, 45, 1.4]),
   S(14, 'On Location, type a ZIP code and click Use ZIP code. The center point comes from the scanner\'s own ZIP table on the card.',
     img='database-zip-search', r=[0.4, 53.4, 18.4, 58.8], c=[14, 56], click=True),
   S(17.5, 'Every search also reads the multi-state file, where systems like STARCOM21 live. In this test data, Two-State Interop Net appears beside the local systems.',
     img='database-zip-search', r=[24.4, 37.2, 67.8, 42.6]),
   S(21, 'Add to favorites list copies the picks into the list open on Program. Nothing is written to the card until Save to card.',
     img='database-added', r=[68.6, 73.8, 97.4, 78], c=[83, 76], click=True),
 ]),
 dict(id='imports', title='Imports and exports', dur=25, kind='shot', tag='RepeaterBook: not usable until RepeaterBook approves SDS Studio · ' + UNTESTED, steps=[
   S(0, 'Import ▾ on the Program toolbar has four importers: CHIRP, ICS 205, RadioReference and RepeaterBook.',
     img='import-menu-repeaterbook', r=[61.4, 38, 95.6, 85], c=[65, 32.5], click=True),
   S(3.5, 'From CHIRP: pick the CSV and name the system and department. CHIRP\'s Tone is transmit-only, so Use transmit tone to receive starts OFF.',
     img='import-chirp', r=[20.6, 34.6, 40, 51]),
   S(7, 'Every import ends with an Import report: a summary, then Skipped, Warning and Note rows with file line numbers.',
     img='import-chirp', r=[20.6, 57.6, 79, 85.4]),
   S(10, 'From an ICS 205 radio plan: each Zone/Group becomes a department, using the RX frequency and RX tone.',
     img='import-ics205', r=[21.6, 28.6, 78.2, 41.8]),
   S(13.5, 'From RadioReference needs a Premium Subscription and an app key. Sign in, look up a ZIP code, then choose systems and categories.',
     img='import-radioreference', r=[49.8, 4.4, 68.8, 10.6], c=[66, 8], click=True, f=[45, 25, 1.3]),
   S(17, 'From RepeaterBook needs RepeaterBook\'s approval of SDS Studio plus your own rbuapp_ token. Every result carries "Data courtesy of RepeaterBook.com."',
     img='import-repeaterbook-results', r=[1.4, 84.6, 98.6, 88.6]),
   S(21, 'Export ▾ → ICS 205 writes the conventional channels as a CSV or a printable form laid out like the FEMA form.',
     img='export-ics205', r=[30.8, 73, 43.4, 78], c=[37, 75.5], click=True),
 ]),
 dict(id='map', title='Map tab', dur=15, kind='shot', tag='How the radio uses rectangle areas: not yet confirmed', steps=[
   S(0, 'The Map tab draws every site and department of the open list on an OpenStreetMap map, with range circles. Blue is a trunked site, red a conventional department.',
     img='map-preview', r=[0.6, 5, 28, 32.2]),
   S(4, 'The selected item turns orange. Drag its circle\'s edge to change the range, from 0.1 to 999.9 miles.',
     img='map-preview', r=[87.8, 46.6, 97.6, 51.8], c=[89.6, 48.6], click=True, f=[70, 50, 1.4]),
   S(7.5, 'Or use Set location here and click the map, or type a Range (miles) and Apply. Edits mark the list unsaved; Save to card writes them.',
     img='map-preview', r=[0.6, 76, 27.6, 94.2], c=[14.4, 82], click=True),
   S(11, 'A dashed box is a rectangle area (Ham, here). The wheel zooms and dragging pans; with the map focused, + and − zoom.',
     img='map-preview', r=[43.8, 20.8, 77.6, 76.2]),
 ]),
 dict(id='trip', title='Trip planner', dur=25, kind='shot', tag=UNTESTED + ': no travel list has been scanned on the road yet', steps=[
   S(0, 'On Map → Trip, add stops in the order you\'ll drive them: type ZIP codes or lat,lon, click the map, or Import GPX….',
     img='trip-4-click-map-stops', r=[0.6, 28.6, 14, 32.6], c=[7, 30.3], click=True),
   S(3.5, 'Each stop is numbered, with ↑ to move it up and ✕ to remove it.',
     img='trip-4-click-map-stops', r=[0.6, 13.6, 27.4, 23.2], c=[43, 29.6], click=True),
   S(7, 'Set the Corridor (miles each side), then Find systems along the route. Only the states the route crosses are searched, plus multi-state systems.',
     img='trip-1-results', r=[0.6, 42.4, 27.2, 46], c=[13.6, 44.2], click=True, extra={'route': True}),
   S(11, 'Systems are listed in the order you reach them, grouped by state leg, with the miles where each one is in reach. Click one to draw it on the map.',
     img='trip-1-results', r=[0.6, 51.6, 27.2, 85.6], extra={'route': True, 'sweep': [1.2, 54, 26.8, 84]}),
   S(15, 'Pick the systems you want, then Create travel list….',
     img='trip-1-results', r=[0.6, 90.4, 27.2, 94.6], c=[14, 92.5], click=True, extra={'route': True}),
   S(17.5, 'Name the new favorites list and click Create.',
     img='trip-2-create-travel-list', r=[31.2, 34.6, 68.4, 66.4], c=[58.3, 63], click=True, f=[48, 50, 1.5]),
   S(21, 'The list is written at once, backup first, with location control on. The scanner then needs GPS, or a location or ZIP set by hand as you travel.',
     img='trip-3-list-created', r=[0.4, 86.4, 27.6, 99.4]),
 ]),
 dict(id='settings', title='Scanner Settings', dur=17.5, kind='shot', tag='Some profile.cfg layouts are garbled in the specification: check after saving', steps=[
   S(0, 'Scanner Settings edits profile.cfg and discvery.cfg on the open card. Scanner model: decides which fields show; one-model fields say SDS100 only or SDS200 only.',
     img='scanner-settings', r=[14.6, 7.2, 34.4, 10.6]),
   S(4, 'Sections run from General to Discovery sessions. Pick one on the left.',
     img='scanner-settings', r=[0.6, 15, 16, 76], c=[8, 27.2], click=True),
   S(7.5, 'Custom search ranges holds up to 10 ranges. + Add range copies the last one with Bank off.',
     img='scanner-settings-custom-search', r=[16.4, 30.6, 93, 41.2], c=[20.4, 44], click=True),
   S(11, 'Fire tone-out lists Tone A and Tone B pages. Yellow ⓘ notes mark places where Uniden\'s specification text is garbled.',
     img='scanner-settings-tone-out', r=[17.2, 22.4, 99, 37.6]),
   S(14.5, 'Save to card backs up the old file with a timestamp and deletes app_data.cfg. SDS Studio never invents a missing record.',
     img='scanner-settings', r=[0.4, 6.8, 8.6, 10.8], c=[4.5, 8.9]),
 ]),
 dict(id='discovery', title='Discovery results', dur=16, kind='shot', tag=UNTESTED + ': Discovery file layouts come from the spec only', steps=[
   S(0, 'Discovery… on the Program toolbar reads the radio\'s own Discovery results from the card. Nothing on the card changes.',
     img='discovery-window', r=[0.4, 9.6, 53.6, 13.2]),
   S(3.5, 'Each find shows Mode / tone, Hits, Last heard, the Database name, and Known? (Known or New). ♪ means the card has recordings.',
     img='discovery-window', r=[0.6, 17.6, 65.4, 33.6]),
   S(7, 'Pick a row for its details and play its recordings.',
     img='discovery-window', r=[66, 43.6, 98.4, 57], c=[69.2, 54.7], click=True),
   S(10, 'What was read from the card opens the list of skipped lines and folders.',
     img='discovery-window-read-report', r=[0.6, 56.6, 99, 75]),
   S(12.5, 'Choose where they go, then Add to favorites list. Undo on the Program tab takes them back out.',
     img='discovery-window-read-report', r=[43.6, 79.4, 56.6, 83.6], c=[50.4, 81.6], click=True),
 ]),
 dict(id='live', title='Live tab', dur=18.5, kind='shot', tag=UNTESTED + ': shown here against a simulated SDS200', steps=[
   S(0, 'Pick USB serial and a port, or Network (SDS200) and its address, then Connect. The badge turns to Connected.',
     img='live', r=[0.5, 6.4, 73, 11.2]),
   S(4, 'The live display shows the list, system, department, channel, frequency, service type, Unit ID, signal, and Vol / Sql.',
     img='live', r=[0.5, 12, 31.2, 43]),
   S(8, 'Act on: picks Channel, Department or System. Hold channel holds it and then reads Release; Resume scan carries on.',
     img='live', r=[0.5, 51, 9.6, 55.6], c=[4.7, 53.2], click=True),
   S(11.5, 'Scanner keys press Menu, Func, Avoid key, Replay and the knob.',
     img='live', r=[0.5, 60.6, 31, 71.8], c=[12, 69.6], click=True),
   S(15, 'Recent hits lists the last 500 transmissions. Every hit is also saved to the activity database.',
     img='live', r=[31.6, 12.4, 99.6, 50]),
 ]),
 dict(id='audio', title='Live audio (SDS200)', dur=20, kind='shot', tag=UNTESTED + ': audio tested against a simulated server only', steps=[
   S(0, 'On Live → Audio, the SDS200 address is filled in. Listen plays the scanner on this computer\'s speakers. The SDS100 has no network port.',
     img='live-audio', r=[31.8, 60.8, 69.2, 64.6], c=[57.7, 62.7], click=True),
   S(4, 'Record each transmission saves every hit while you are listening and connected.',
     img='live-audio', r=[31.8, 71.2, 59, 75.2], c=[50.1, 73.2], click=True),
   S(7.5, 'Audio comes over RTSP on port 554 as G.711 µ-law packets, then plays on your speakers. Only one listener at a time.', dia='audio'),
   S(11.5, 'Each hit\'s start and end come from the scanner\'s status, so every transmission becomes its own WAV file in a dated folder.', dia='audio'),
   S(15.5, 'With Transcription ON in Preferences, a Whisper model file on your computer writes a .txt transcript beside each recording. Nothing is sent out.', dia='audio'),
 ]),
 dict(id='waterfall', title='Waterfall, analysis, rig link', dur=19, kind='shot', tag=UNTESTED + ': waterfall and analysis units unconfirmed', steps=[
   S(0, 'Waterfall: Enter waterfall mode, then Start waterfall. The last 300 lines scroll by with lower, center and upper frequency labels.',
     img='live-waterfall', r=[32, 64.8, 99.4, 96.4], c=[49.2, 59.6], click=True, f=[66, 70, 1.3]),
   S(4.5, 'Site analysis: pick a Mode such as Current Activity and a Site index, then Start. The scanner must be in Scan mode.',
     img='live-analysis', r=[31.8, 57.2, 85.6, 62.2], c=[73.2, 59.7], click=True),
   S(8.5, 'Rows show LCN, Frequency, TGID, Unit ID, Mode and Type / status. Resume scan stops it.',
     img='live-analysis', r=[31.8, 69, 99.4, 92.6]),
   S(12, 'Rig link talks to Hamlib\'s rigctld (port 4532). Follow scanner tunes your rig to each hit, at most once a second.',
     img='live-riglink', r=[31.8, 63.4, 66.4, 71.8], c=[35.6, 69.2], click=True),
   S(15.5, 'Or click Tune rig on any hit. NFM tunes as FM, because Hamlib has no narrow-FM mode.',
     img='live-riglink', r=[91.6, 18.2, 98.6, 48], c=[95, 26.6], click=True),
 ]),
 dict(id='activity', title='Activity tab', dur=20, kind='shot', tag='Import from card: ' + UNTESTED + ' (no real card log yet)', steps=[
   S(0, 'Activity holds every logged hit. Filter by Show (Today, Last 7 days, Last 30 days, Custom range), by System, or by search text.',
     img='activity-hits', r=[0.4, 6.6, 66.2, 11.6]),
   S(3.5, 'Hits shows Time, System, Department, Channel, Freq / TGID, Unit, Length and Transcript. Click one for its details and ▶ Play.',
     img='activity-hits', r=[0.6, 53.8, 73.2, 57.2], c=[30, 55.5], click=True),
   S(7.5, 'Reports shows the busiest channels and talkgroups, By hour of day and By day of week, by number of transmissions or Total airtime.',
     img='activity', r=[0.4, 25.6, 99, 72.4]),
   S(11.5, 'Unit names: type a name for a radio\'s unit ID and Save. Export names to favorites list… puts them in a trunked system.',
     img='activity-units', r=[22.2, 87.6, 45, 91.8], c=[30, 89.7], click=True),
   S(15.5, 'Import from card… reads the radio\'s own activity logs and recordings. Running it again never adds duplicates.',
     img='activity-import-from-card-report', r=[0.6, 8.4, 50, 29.6]),
 ]),
 dict(id='reports', title='Reports', dur=20.5, kind='shot', tag='Database matching rules are SDS Studio\'s own · PDF checked on Linux only', steps=[
   S(0, 'Activity → Export ICS 214… turns exactly the hits the filter shows into FEMA\'s ICS 214 Activity Log.',
     img='activity-export-ics214-button', r=[66.2, 14, 76.2, 22], c=[71, 18], click=True),
   S(3.5, 'Fill in the Incident name, operational period, name, ICS position and Prepared by.',
     img='export-ics214', r=[0.6, 12.2, 99, 54.4]),
   S(6.5, 'The preview counts hits and rows: 26 hits → 22 activity rows, 2 pages. Collapse repeated hits merges a busy channel.',
     img='export-ics214', r=[0.6, 61.6, 99, 94]),
   S(9.5, 'Save CSV…, Save printable form… or Save PDF… (needs LibreOffice).',
     img='export-ics214', r=[12.2, 94.4, 29.6, 98.6], c=[21, 96.5], click=True),
   S(12.5, 'Program → Check against database… compares your list with the card\'s database: Renamed, Gone, New and Service type rows.',
     img='db-changes', r=[1, 14.6, 74, 18.6]),
   S(15.5, 'Apply on a row, or Apply all safe changes, takes renames and additions only. Each is one Undo step, and nothing is removed from your list.',
     img='db-changes', r=[11.4, 10.2, 27.6, 14], c=[19.6, 12.1], click=True),
   S(18, 'The changes land in the list on the Program tab, unsaved. Save to card writes them.',
     img='db-changes-applied', r=[0.4, 96.2, 45, 99.6]),
 ]),
 dict(id='alerts', title='Alerts', dur=23, kind='shot', tag=UNTESTED + ': no live ntfy server or MQTT broker yet', steps=[
   S(0, 'Alerts → Rules: each rule checks every logged hit. Structure fire matches Fire Dispatch|Fire Tac* on Sample P25.',
     img='alerts', r=[0.6, 19.6, 30.4, 40]),
   S(3.5, 'An empty box matches anything. Use * and ?, | between choices, and ranges such as 1000-1099 for talkgroup and unit IDs.',
     img='alerts', r=[31.6, 49.4, 64, 55.4]),
   S(7, 'Trigger: When someone starts talking or When they stop talking. Quiet time keeps a busy channel from flooding your phone.',
     img='alerts', r=[65.4, 15.6, 98, 48.6]),
   S(10.5, 'Send to Phone (ntfy) and Home Assistant (MQTT), then Save rules. They take effect at once.',
     img='alerts', r=[14.2, 83, 21.4, 87], c=[17.8, 85], click=True, f=[45, 70, 1.3]),
   S(13, 'Every hit is saved to the local activity database first. Alerts are best-effort extras that never stop a hit from being logged.', dia='alerts'),
   S(16.5, 'A match pushes a notification to your phone through ntfy, with the rule\'s priority and tags.', dia='alerts'),
   S(19.5, 'It is also published over MQTT. Home Assistant gets a device with sensors for Receiving, System, Channel, Talkgroup ID, Unit ID and more.', dia='alerts'),
 ]),
 dict(id='prefs', title='Preferences and updates', dur=14, kind='shot', steps=[
   S(0, 'Preferences sets the recordings folder, its size and age limits, and Transcription with your own Whisper Model file.',
     img='preferences', r=[0.6, 25.6, 77.2, 68.8]),
   S(4, 'Each section has Reset to defaults. Save and Undo changes sit at the bottom.',
     img='preferences', r=[0.4, 92, 14.2, 96.6], c=[2.6, 94.3]),
   S(7, 'Updates: Check automatically, or Check now. It only tells you; it never downloads anything. This test build shows the message for a check that failed.',
     img='preferences-2', r=[0.6, 32.6, 77.2, 50.2], c=[19.6, 44], click=True),
   S(10.5, 'When a newer release exists, a yellow bar says so, with Download (opens the release page) and Dismiss.',
     img='update-banner', r=[0, 0, 38.4, 4], c=[28, 2], f=[25, 10, 1.9]),
 ]),
 dict(id='cli', title='The sds command line', dur=26, kind='term', tag='Run on a copy of the synthetic test card and a simulated SDS200', steps=[
   S(0, 'sds lists shows the favorites lists on a card, with their quick keys and counts.'),
   S(3.8, 'sds validate checks every list before it goes into the radio. Exit code 1 means errors.'),
   S(7.3, 'sds card-info reads the model, ESN, firmware, database age and table versions from the card.'),
   S(11, 'sds db searches the card\'s HomePatrol database by state, county, ZIP code, location or name.'),
   S(15, 'Every write backs up first: new-list made a backup, and sds backups shows how it differs from the card now.'),
   S(20, 'Live commands take --serial or --udp. Here status and monitor talk to a simulated SDS200 on this computer.'),
 ]),
 dict(id='station', title='Station server and web remote', dur=19, kind='phone', tag=UNTESTED + ': shown with two simulated SDS200s', steps=[
   S(0, 'sdsstudio-server runs headless, often on a Raspberry Pi, and serves the web remote on port 8536. The first visit asks for the access token.',
     img='wr-token', r=[10.6, 56, 89.4, 69.8], c=[50, 66], tap=True, click=True),
   S(4, 'Each scanner gets a card: name, RX badge, channel, system › department, frequency, TG and signal. This station watches two SDS200s.',
     img='wr-live', r=[3, 6, 97, 44]),
   S(8, 'Pick Channel, Dept or System, then tap Hold.',
     img='wr-live', r=[6.6, 30.2, 27, 36.8], c=[17, 33.4], tap=True, click=True),
   S(10.5, 'The button turns to Release and a toast confirms the command: Holding channel \'Sheriff Dispatch\'.',
     img='wr-hold', r=[24.6, 90.4, 75.2, 97.8]),
   S(14.5, 'Recent hits lists the last 50 transmissions from every scanner. Keep the station on your home network or a VPN; never port-forward it.',
     img='wr-hits', r=[3, 0.4, 97, 96.8]),
 ]),
]

# Terminal transcript for the CLI scene: [(command, [output lines])] per step. Real output from the
# fixture card copy (folder SDSCARD) and a simulated SDS200; the activity.db path is shortened to the
# Linux default location.
TERM = [
  [('# a copy of the synthetic test card, in a folder named SDSCARD', None),
   ('sds lists SDSCARD', ['SDS200  firmware 1.25.00', 'Data folder: SDSCARD/BCDx36HP', '',
     '  ● QK 1   My Local                         f_000001.hpd  2 systems, 3 channels, 2 talkgroups'])],
  [('sds validate SDSCARD', ['== My Local: OK', '', '0 error(s), 0 warning(s).'])],
  [('sds card-info SDSCARD', ['Card:        SDSCARD/BCDx36HP', 'Model:       SDS200', 'ESN:         00000-000000000-001',
     'Firmware:    1.25.00', 'Database:    10/01/2026 12:34:56  (19 days old)', 'ZIP table:   1.00.00  (ZipTable_V1_00_00.dat)',
     'City table:  1.00.00  (CityTable_V1_00_00.dat)', 'Favorites:   1 list (2 systems, 3 channels, 2 talkgroups)'])],
  [('sds db SDSCARD --near 40.05,-90.05 --radius 20 --state TL', ['HomePatrol database dated 10/01/2026 12:34:56 — 2 states/provinces.',
     '  Testland Regional P25                    P25Standard      2 dept, 2 sites  0.0 mi, 3 matching part(s)',
     '  Alpha County                             Conventional     3 dept, 0 sites  4.4 mi, 2 matching part(s)',
     '  Testland State Police                    Conventional     2 dept, 0 sites  8.7 mi, 1 matching part(s)',
     "3 system(s). Add them to a favorites list from the desktop app's Database tab."])],
  [('sds new-list SDSCARD "Fox River Trip"', ["Created 'Fox River Trip' as f_000002.hpd."]),
   ('sds backups SDSCARD', ['Backups in SDSCARD/SdsStudio_backups', '',
     '  favorites_lists_20261020_224429          2026-10-20 22:44:29  Favorites lists: 1 favorites list, 2 files, 1.8 KB',
     '      Lists: My Local (f_000001.hpd)',
     '      Compared with the card now: 1 made since; list names, quick keys or on/off settings in f_list.cfg differ.',
     '        Only on card    Fox River Trip (f_000002.hpd): Made after this backup; restoring the whole backup removes it (it goes into the safety backup first).',
     '', 'Restore one with: sds restore "SDSCARD" <backup-name> [--list f_000001.hpd]'])],
  [('# a simulated SDS200 listening on this computer', None),
   ('sds status --udp 127.0.0.1 --udp-port 50611', ['SDS200  Version 1.23.04  via UDP 127.0.0.1:50611', 'Mode:       Trunk Scan', 'List:       Home',
     'System:     Illinois StarCom21', 'Department: McHenry County Sheriff', 'Channel:    Sheriff Dispatch  851.2125MHz  Law Dispatch',
     'Volume 12  Squelch 3  Signal 3/4  RECEIVING']),
   ('sds monitor --udp 127.0.0.1 --udp-port 50611', ['Monitoring 127.0.0.1. Hits are saved to ~/.config/SdsStudio/activity.db. Ctrl+C to stop.',
     '22:44:07  [Connecting]', '22:44:07  [Connected]',
     '22:44:08  ■ Illinois StarCom21 / McHenry County Sheriff / Sheriff Dispatch  851.2125MHz TG 1234  1s',
     '22:44:11  ■ Illinois StarCom21 / McHenry County Fire / Fire Dispatch 1  851.2125MHz TG 2210  2s',
     '22:44:14  ■ Illinois StarCom21 / ISP District 2 / District 2 Patrol  851.2125MHz TG 4410  2s'])],
]

used = set()
for sc in SCENES:
    for st in sc['steps']:
        if 'img' in st:
            used.add(st['img'])
imgs = {}
sizes = {}
from PIL import Image
for n in sorted(used):
    p = os.path.join(HERE, 'img', n + '.webp')
    imgs[n] = 'data:image/webp;base64,' + base64.b64encode(open(p, 'rb').read()).decode()
    sizes[n] = Image.open(p).size

auds = {}
for sc in SCENES:
    auds[sc['id']] = ['data:audio/mpeg;base64,' + base64.b64encode(open(os.path.join(HERE, 'audio', f"{sc['id']}-{i}.mp3"), 'rb').read()).decode()
                      for i in range(len(sc['steps']))]
_d = json.load(open(os.path.join(HERE, 'audio', 'durations.json')))
adur = {sc['id']: [_d[f"{sc['id']}-{i}"] for i in range(len(sc['steps']))] for sc in SCENES}
tpl = open(os.path.join(HERE, 'template.html'), encoding='utf-8').read()
out = (tpl.replace('/*__SCENES__*/', json.dumps(SCENES, ensure_ascii=False))
          .replace('/*__TERM__*/', json.dumps(TERM, ensure_ascii=False))
          .replace('/*__SIZES__*/', json.dumps(sizes))
          .replace('/*__IMAGES__*/', json.dumps(imgs))
          .replace('/*__AUDIO__*/', json.dumps(auds))
          .replace('/*__ADUR__*/', json.dumps(adur)))
dst = os.path.join(HERE, '..', 'published', 'SdsStudio_Tour.html')
open(dst, 'w', encoding='utf-8').write(out)
print('wrote', dst, os.path.getsize(dst) // 1024, 'KB;', len(used), 'images;', 'total', sum(s['dur'] for s in SCENES), 's')
