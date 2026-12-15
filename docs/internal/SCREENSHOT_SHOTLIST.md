# SDS Studio — screenshot shot list

*Generated from `docs/internal/screenshots/shotlist.json` by `python docs/screenshots/capture.py --list`. Do not edit by hand.*

**AUTO** pictures are retaken by `python docs/screenshots/capture.py`. **LIVE** and **PHOTO** pictures are taken by the owner.

## For the owner (LIVE / PHOTO)

| File | What to show | Used by |
|---|---|---|
| `live-analysis.png` | Site analysis running in Current Activity mode on site index 1. | user-manual/13-waterfall-analysis-riglink.json |
| `live-audio.png` | The Audio panel on the Live tab, before listening: SDS200 address, Listen and Mute, the Volume slider, Record each transmission, and the recordings folder. | user-manual/12-live-audio.json |
| `live-riglink.png` | The Live tab, connected to an SDS200: the connection bar, the dark status card with Control and Scanner keys under it, Recent hits on the right, and the panel tabs (here Rig link) underneath. | user-manual/11-live-tab.json |
| `live-waterfall.png` | The Waterfall panel running: the buttons along the top, the line count, and the band edges under the picture. | user-manual/13-waterfall-analysis-riglink.json |

## Made by capture.py (AUTO)

| File | Scene | Used by |
|---|---|---|
| `activity-export-ics214-button.png` | tab=Activity | user-manual/16-reports-ics214-db-changes.json |
| `activity-hits.png` | tab=Activity, subtab=Hits, example_activity=True, select_row=0 | user-manual/14-activity-tab.json |
| `activity-import-from-card-report.png` | tab=Activity, click=Import from card… | user-manual/15-discovery-card-logs.json |
| `activity-units.png` | tab=Activity, subtab=Unit names, example_activity=True, click=Export names to favorites list… | user-manual/14-activity-tab.json |
| `activity.png` | tab=Activity, subtab=Reports, example_activity=True | user-manual/14-activity-tab.json |
| `alerts-mqtt.png` | tab=Alerts, subtab=Home Assistant (MQTT) | user-manual/17-alerts-tab.json |
| `alerts-ntfy.png` | tab=Alerts, subtab=Phone alerts (ntfy) | user-manual/17-alerts-tab.json |
| `alerts.png` | tab=Alerts, subtab=Rules, files={'.config/SdsStudio/alert-rules.json': 'docs/screenshots/scene-data/alert-rules.json'} | user-manual/17-alerts-tab.json |
| `backups-compare.png` | tab=Program, click=Backups…, set={'SelectedList': 'My Local'}, expand=True, card_folders={'BCDx36HP/favorites_lists': 'docs/screenshots/scene-data/backups-card/BCDx36HP/favorites_lists', 'SdsStudio_backups': 'docs/screenshots/scene-data/backups-card/SdsStudio_backups'} | user-manual/05-copy-to-card-backups.json |
| `backups-restore-confirm.png` | tab=Program, click=Backups…, set={'SelectedList': 'My Local'}, expand=True, run=RestoreListCommand, card_folders={'BCDx36HP/favorites_lists': 'docs/screenshots/scene-data/backups-card/BCDx36HP/favorites_lists', 'SdsStudio_backups': 'docs/screenshots/scene-data/backups-card/SdsStudio_backups'} | (not used) |
| `backups-restore-report.png` | tab=Program, click=Backups…, set={'SelectedList': 'My Local'}, run=RestoreListCommand, then_click=Restore, card_folders={'BCDx36HP/favorites_lists': 'docs/screenshots/scene-data/backups-card/BCDx36HP/favorites_lists', 'SdsStudio_backups': 'docs/screenshots/scene-data/backups-card/SdsStudio_backups'} | user-manual/05-copy-to-card-backups.json |
| `bulk-edit.png` | tab=Program, tree=Sample County,Sample P25, select_row=0,1,2,3,4, set={'Program.BulkEdit.SelectedField': 'Modulation', 'Program.BulkEdit.Value': 'nfm'}, run=Program.BulkEdit.ApplyCommand | user-manual/04-program-editing-tools.json |
| `copy-to-card-preview.png` | tab=Program, click=Copy to another card…, set={'TargetPath': '{home}/Documents/SDS200 card'}, run=RefreshCommand, expand=True, card_folders={'BCDx36HP/favorites_lists': 'docs/screenshots/scene-data/backups-card/BCDx36HP/favorites_lists'}, home_folders={'Documents/SDS200 card': 'docs/screenshots/scene-data/sync-target-card'} | user-manual/05-copy-to-card-backups.json |
| `copy-to-card-report.png` | tab=Program, click=Copy to another card…, set={'TargetPath': '{home}/Documents/SDS200 card'}, run=ApplyCommand, card_folders={'BCDx36HP/favorites_lists': 'docs/screenshots/scene-data/backups-card/BCDx36HP/favorites_lists'}, home_folders={'Documents/SDS200 card': 'docs/screenshots/scene-data/sync-target-card'} | user-manual/05-copy-to-card-backups.json |
| `database-added.png` | tab=Database, env={'SDSSTUDIO_DEV_DATABASE_DEMO': 'added'} | user-manual/06-database-tab.json |
| `database-header-freshness.png` | tab=Database, hpdb_age_days=59 | user-manual/06-database-tab.json |
| `database-zip-search.png` | tab=Database, card_folders={'BCDx36HP/HPDB': 'docs/screenshots/scene-data/trip-card/BCDx36HP/HPDB', 'BCDx36HP/firmware': 'docs/screenshots/scene-data/trip-card/BCDx36HP/firmware'}, steps=['Database.SearchMode=ByLocation', 'Database.ZipCode=10002', 'Database.UseZipCodeCommand', 'Database.RadiusMiles=10.5', 'Database.SearchCommand', 'Database.SelectedNode=Harbor City', 'Database.Results[Harbor City].IsExpanded=true'], hpdb_age_days=17 | user-manual/06-database-tab.json |
| `database.png` | tab=Database, env={'SDSSTUDIO_DEV_DATABASE_DEMO': 'search'} | user-manual/06-database-tab.json |
| `db-changes-applied.png` | tab=Program, click=Check against database…, card_folders={'BCDx36HP/HPDB': 'docs/screenshots/scene-data/db-changes-card/BCDx36HP/HPDB'}, card_files={'BCDx36HP/favorites_lists/f_000001.hpd': 'docs/screenshots/scene-data/db-changes-card/BCDx36HP/favorites_lists/f_000001.hpd'}, run=ApplyAllCommand, close_popup=True | user-manual/16-reports-ics214-db-changes.json |
| `db-changes.png` | tab=Program, click=Check against database…, card_folders={'BCDx36HP/HPDB': 'docs/screenshots/scene-data/db-changes-card/BCDx36HP/HPDB'}, card_files={'BCDx36HP/favorites_lists/f_000001.hpd': 'docs/screenshots/scene-data/db-changes-card/BCDx36HP/favorites_lists/f_000001.hpd'} | user-manual/16-reports-ics214-db-changes.json |
| `discovery-window-read-report.png` | tab=Program, click=Discovery…, expand=True | user-manual/15-discovery-card-logs.json |
| `discovery-window.png` | tab=Program, click=Discovery…, select_row=4,2, run=AddToFavoritesCommand | user-manual/15-discovery-card-logs.json |
| `export-ics205.png` | tab=Program, click=ICS 205 radio plan (CSV or printable form)…, set={'IncidentName': 'Fox River Flood', 'PreparedByName': 'Jim, KE4CON', 'OperationalPeriodTimeFrom': '07:00', 'OperationalPeriodTimeTo': '19:00'} | user-manual/07-import-export.json |
| `export-ics214.png` | tab=Activity, example_activity=True, click=Export ICS 214…, set={'IncidentName': 'Fox River Flood 2026', 'UnitName': 'Communications Unit', 'HomeAgency': 'Sample County ARES', 'ResourcesText': 'J. Smith, Radio Operator, Sample County ARES', 'PreparedByName': 'Jim Smith, KE4CON', 'CollapseMinutes': '5'} | user-manual/16-reports-ics214-db-changes.json |
| `import-chirp.png` | tab=Program, click=From CHIRP (CSV file)…, files={'Documents/chirp_sample.csv': 'SdsStudio.Tests/Fixtures/Import/chirp_sample.csv'}, set={'FilePath': '{home}/Documents/chirp_sample.csv', 'DepartmentName': 'chirp_sample', 'SkipBecomesAvoid': 'true'}, run=ImportCommand | user-manual/07-import-export.json |
| `import-ics205.png` | tab=Program, click=From an ICS 205 radio plan (CSV file)…, files={'Documents/ics205_sample.csv': 'SdsStudio.Tests/Fixtures/Import/ics205_sample.csv'}, set={'FilePath': '{home}/Documents/ics205_sample.csv', 'SystemName': 'River Flood'}, run=ImportCommand | user-manual/07-import-export.json |
| `import-menu-repeaterbook.png` | tab=Program, open_menu=Import ▾ | user-manual/07-import-export.json |
| `import-radioreference-report.png` | not scripted yet | (not used) |
| `import-radioreference.png` | tab=Program, click=From RadioReference…, radioreference_replies=SdsStudio.Tests/Fixtures/RadioReference, set={'Username': 'ke4con', 'Password': 'example', 'AppKey': 'example', 'ZipCode': '52401'}, run=LookUpCommand, set_after={'Systems[SARA Network].IsSelected': 'true', 'Categories[Linn County].Items[Linn County].IsSelected': 'true'} | user-manual/07-import-export.json |
| `import-repeaterbook-report.png` | tab=Program, click=From RepeaterBook (ham repeaters)…, repeaterbook_results=SdsStudio.Tests/Fixtures/RepeaterBook/export_mchenry.json, run=ImportCommand | user-manual/07-import-export.json |
| `import-repeaterbook-results.png` | tab=Program, click=From RepeaterBook (ham repeaters)…, repeaterbook_results=SdsStudio.Tests/Fixtures/RepeaterBook/export_mchenry.json | user-manual/07-import-export.json |
| `import-repeaterbook.png` | tab=Program, click=From RepeaterBook (ham repeaters)… | (not used) |
| `live.png` | not scripted yet | (not used) |
| `map-preview.png` | tab=Map | user-manual/08-map-tab.json |
| `preferences-2.png` | tab=Preferences, scroll_end=True | user-manual/18-preferences-updates.json |
| `preferences.png` | tab=Preferences | user-manual/18-preferences-updates.json |
| `program-editing.png` | tab=Program | installation-guide/07-first-launch.json, user-manual/03-program-tab.json, user-manual/04-program-editing-tools.json |
| `quick-key-planner.png` | tab=Program, subtab=Quick Keys | user-manual/04-program-editing-tools.json |
| `scanner-settings-custom-search.png` | tab=Scanner Settings, section=Custom search ranges | user-manual/10-scanner-settings.json |
| `scanner-settings-tone-out.png` | tab=Scanner Settings, section=Fire tone-out | user-manual/10-scanner-settings.json |
| `scanner-settings.png` | tab=Scanner Settings | user-manual/10-scanner-settings.json |
| `trip-1-results.png` | tab=Map, subtab=Trip, online_map=True, steps=['Map.Trip.NewStopText=10001,10002,20002,20009', 'Map.Trip.AddStopCommand', 'Map.Trip.FindCommand', 'Map.Trip.PickAllCommand', 'Map.Trip.SelectedRow=Prairie Regional P25'], card_folders={'BCDx36HP/HPDB': 'docs/screenshots/scene-data/trip-card/BCDx36HP/HPDB', 'BCDx36HP/firmware': 'docs/screenshots/scene-data/trip-card/BCDx36HP/firmware'} | user-manual/09-trip-planner.json |
| `trip-2-create-travel-list.png` | tab=Map, subtab=Trip, steps=['Map.Trip.NewStopText=10001,10002,20002,20009', 'Map.Trip.AddStopCommand', 'Map.Trip.FindCommand', 'Map.Trip.PickAllCommand'], run=Map.Trip.CreateTravelListCommand, card_folders={'BCDx36HP/HPDB': 'docs/screenshots/scene-data/trip-card/BCDx36HP/HPDB', 'BCDx36HP/firmware': 'docs/screenshots/scene-data/trip-card/BCDx36HP/firmware'} | user-manual/09-trip-planner.json |
| `trip-3-list-created.png` | tab=Map, subtab=Trip, online_map=True, steps=['Map.Trip.NewStopText=10001,10002,20002,20009', 'Map.Trip.AddStopCommand', 'Map.Trip.FindCommand', 'Map.Trip.PickAllCommand'], run=Map.Trip.CreateTravelListCommand, then_click=Create, card_folders={'BCDx36HP/HPDB': 'docs/screenshots/scene-data/trip-card/BCDx36HP/HPDB', 'BCDx36HP/firmware': 'docs/screenshots/scene-data/trip-card/BCDx36HP/firmware'} | user-manual/09-trip-planner.json |
| `trip-4-click-map-stops.png` | tab=Map, subtab=Trip, online_map=True, steps=['Map.Trip.ToggleDrawingCommand', 'Map.Trip.AddPoint(42.3148,-88.4481)', 'Map.Trip.AddPoint(42.6000,-88.8800)', 'Map.Trip.AddPoint(42.8000,-89.1500)', 'Map.Trip.FitRouteCommand'], card_folders={'BCDx36HP/HPDB': 'docs/screenshots/scene-data/trip-card/BCDx36HP/HPDB', 'BCDx36HP/firmware': 'docs/screenshots/scene-data/trip-card/BCDx36HP/firmware'} | user-manual/09-trip-planner.json |
| `update-banner.png` | tab=Program, fake_update=1.1.0 | user-manual/01-introduction.json, user-manual/02-tour-of-the-window.json |
| `web-remote-preview.png` | web_remote=docs/screenshots/scene-data/web-remote.json | user-manual/20-station-server-web-remote.json |
