# Dynamic Island for Windows

island แบบ iPhone กลางขอบบนจอ ตอนว่างเป็นแคปซูลเล็กๆ ลอยอยู่ พอมีอะไรแสดงจะห้อยลงมาจากขอบบนแบบ notch
ขยาย/หดด้วยแอนิเมชันสปริง (WPF, .NET 10)

| สิ่งที่แสดง | ที่มา |
|---|---|
| เพลงที่กำลังเล่น (ปก, ชื่อเพลง, ปุ่ม ⏮ ⏯ ⏭, เนื้อเพลงตามจังหวะ) | Windows media session: Spotify, YouTube ในเบราว์เซอร์ ฯลฯ เนื้อเพลงจาก lrclib.net |
| ระดับเสียง / ปิดเสียง | อุปกรณ์เสียงหลัก |
| เสียบสายชาร์จ, แบตต่ำ | Windows power API (เฉพาะโน้ตบุ๊ก) |
| เวลา วันที่ และแบตเตอรี่ / ตั้งเวลาด่วน | เอาเมาส์ชี้ island ตอนว่าง / ปุ่มตั้งเวลาในแถบคลิกขวา |
| สถานะ Claude Code | Claude Code hooks → `POST /claude` |
| ข้อความอะไรก็ได้ | `POST /notify` |
| ชั้นวางไฟล์ (File shelf) | ลากไฟล์/โฟลเดอร์มาวางบน island |
| ไฟล์ที่กำลังดาวน์โหลดจากเบราว์เซอร์ | โฟลเดอร์ Downloads (Chrome, Edge, Firefox ฯลฯ) |

progress bar มีให้ในหลายที่: การอัปเดตแอป (MB / %), timer นับถอยหลัง, Claude ตอนกำลังทำงาน (แถบวิ่ง),
แจ้งเตือน (แถบเล็กๆ ด้านล่างบอกว่าเหลือเวลาอีกเท่าไหร่ก่อนหายไป), ดาวน์โหลด และ `POST /notify` ที่ส่ง `progress`

เอาเมาส์ชี้ = ขยาย, คลิกขวา = แถบไอคอน (⏱ ตั้งเวลา, ซ่อน, file shelf, ⚙ Settings, ออก), คลิกไอคอนใน tray = เปิดหน้าต่าง Settings
island จะซ่อนตัวเองเมื่อมีแอปเต็มจอ (เกม, วิดีโอ)

ซ่อน/แสดง island ได้เอง: คลิกขวาที่ tray → "Hide island" / "Show island", ปุ่มซ่อนในแถบคลิกขวา, คีย์ลัด **Ctrl+Alt+H**
(ปิดได้ใน Settings → General) หรือ `POST /visibility` สถานะซ่อนจะจำไว้แม้ปิดเปิดแอปใหม่
ตอนซ่อนอยู่ (ทั้งซ่อนเองและซ่อนเพราะเต็มจอ) แจ้งเตือนสำคัญจะยังโผล่ขึ้นมา แล้วซ่อนกลับเมื่อหมดเวลา ได้แก่
Claude ต้องการให้ตอบ (Notification / PermissionRequest) และ `POST /notify` ที่ส่ง `"priority":"high"` (หรือ `urgent` / `critical` / ตัวเลข ≥ 2) หรือ `"important":true`

## Download

โหลดได้จากหน้า [Releases](https://github.com/StarNight339/Dynamic-Island-for-Windows/releases) มี 2 แบบ

| ไฟล์ | ขนาด | |
|---|---|---|
| `DynamicIsland-<version>-win-x64.exe` | ~30 MB | ต้องติดตั้ง [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64) ก่อน |
| `DynamicIsland-<version>-win-x64-standalone.exe` | ~80 MB | รวม runtime มาแล้ว ดับเบิลคลิกได้เลย |

### เลขเวอร์ชันและ release อัตโนมัติ

ทุกครั้งที่ push เข้า `main` (รวมถึงตอน merge PR) GitHub Actions จะ build, รันเทสต์ แล้วปล่อย release ใหม่ให้เอง
ถ้าไม่อยากให้ปล่อย release ให้ใส่ `[skip release]` ไว้ในข้อความ commit

รูปแบบเวอร์ชันคือ **`0.X.Y-Z`** เช่น `v0.4.1-F`

| ส่วน | ความหมาย |
|---|---|
| `X` (0–9) | version ขยับเมื่อ patch เกิน 9 (0.4.9 → 0.5.0) |
| `Y` (0–9) | patch ขยับ +1 ทุก release |
| `Z` (A–Z) | ประเภทการเปลี่ยนแปลง ดูจากชื่อ branch ของ PR (`feature/...`, `fix/...`) หรือคำนำหน้า commit (`feat:`, `fix:`, `Add ...`) |

| Z | ประเภท | branch / คำนำหน้า commit |
|---|---|---|
| F | ฟีเจอร์ใหม่ | feat, feature, add |
| B | แก้บั๊ก | fix, bugfix, hotfix, bug |
| U | หน้าตา / UI | ui, style, design |
| P | ความเร็ว | perf, performance |
| R | ปรับโค้ด | refactor, cleanup |
| S | ความปลอดภัย | security, sec |
| D | เอกสาร | docs, doc, readme |
| T | เทสต์ | test, tests |
| C | CI / build | ci, build, release |
| M | อื่นๆ | chore และคำอื่นทั้งหมด |

คำนวณเวอร์ชันถัดไปเองได้ด้วย `.github/scripts/next-version.ps1` ถึง 0.9.9 แล้ว CI จะหยุดให้ตัดสินใจรูปแบบต่อไปเอง
ยังสร้าง release เองบน GitHub ได้เหมือนเดิม workflow จะ build ไฟล์แล้วแนบให้

### Auto update

ตั้งแต่ v0.3.0 แอปเช็ค release ล่าสุดบน GitHub หลังเปิด 30 วินาที และทุก 6 ชั่วโมง ถ้ามีเวอร์ชันใหม่จะโหลดไฟล์แบบเดียวกับที่ใช้อยู่
(standalone หรือไม่) มาแทนที่ แล้วรีสตาร์ทเอง ปิดได้ หรือกดเช็คเองได้ที่ Settings → About

- ระหว่างโหลดจะมี progress bar บน island บอก MB และ % ที่โหลดไปแล้ว
- tag ของ release ต้องเป็นเลขเวอร์ชัน เช่น `v0.4.1-F` หรือ `v0.3.0` (workflow ฝังเลขนี้ลงใน exe) และต้องไม่ติ๊ก pre-release
- เวอร์ชัน v0.4.0 ลงไปอ่าน tag ที่มี `-Z` ไม่ออก ต้องโหลด v0.4.1 ไปติดตั้งเองหนึ่งครั้ง หลังจากนั้นจะอัปเดตเองได้ตามปกติ
- อัปเดตเองได้เฉพาะไฟล์ exe เดี่ยวจากหน้า Releases ตัวที่ build เอง (`dotnet run`) จะแค่เปิดหน้าดาวน์โหลดให้
- ถ้าวาง exe ไว้ในโฟลเดอร์ที่ไม่มีสิทธิ์เขียน (เช่น Program Files) จะอัปเดตไม่ได้

## Run

```powershell
dotnet run
# หรือ build แบบไฟล์เดียว (ใช้ --no-self-contained; บน .NET 10 "--self-contained false" จะกลายเป็น true)
dotnet publish -c Release -r win-x64 --no-self-contained -p:PublishSingleFile=true
```

## Local API (`http://localhost:5179/`)

รับเฉพาะ request จากโปรแกรมในเครื่อง (curl, Python, hook ฯลฯ) ถ้ามี header `Origin` (เช่นเรียกจากหน้าเว็บในเบราว์เซอร์) จะได้ 403 เพื่อกันเว็บอื่นแอบส่งแจ้งเตือนปลอม และ body ต้องไม่เกิน 8 MB

```powershell
# แจ้งเตือน: icon = ตัวอักษร Segoe Fluent Icons หรืออีโมจิ, image = รูป (แทน icon), color = hex, duration = วินาที
curl.exe -s localhost:5179/notify -H "Content-Type: application/json" -d '{\"title\":\"Build passed\",\"body\":\"All 42 tests green\",\"color\":\"#34C759\",\"duration\":5}'

# อีโมจิสี (ใช้ได้ทั้งใน icon, title, body)
curl.exe -s localhost:5179/notify -H "Content-Type: application/json" -d '{\"title\":\"เสร็จแล้ว 🎉\",\"icon\":\"🤖\",\"color\":\"#3A3A3C\"}'

# รูปภาพแทน icon: URL, path ในเครื่อง หรือ data:image/png;base64,... (ไม่เกิน 5 MB, PNG/JPG/GIF/BMP/ICO; GIF หลายเฟรมจะเล่นวนเป็นภาพเคลื่อนไหว)
curl.exe -s localhost:5179/notify -H "Content-Type: application/json" -d '{\"title\":\"GitHub\",\"body\":\"New PR\",\"image\":\"https://github.com/fluidicon.png\"}'

# แจ้งเตือนสำคัญ: โผล่ขึ้นมาแม้ island ถูกซ่อนอยู่ (priority = high | urgent | critical หรือ important = true)
curl.exe -s localhost:5179/notify -H "Content-Type: application/json" -d '{\"title\":\"Deploy failed\",\"body\":\"prod rolled back\",\"color\":\"#FF3B30\",\"priority\":\"high\"}'

# ซ่อน / แสดง island: hidden = true | false, ไม่ส่ง = สลับ
curl.exe -s localhost:5179/visibility -H "Content-Type: application/json" -d '{\"hidden\":true}'

# แถบความคืบหน้า: progress = 0-100, ส่ง id เดิมซ้ำเพื่ออัปเดต (ฟิลด์ที่ไม่ส่งจะคงค่าเดิม)
# ถึง 100 จะเป็นสีเขียวแล้วหายไปใน ~3 วินาที, ถ้าไม่มีอัปเดตเกิน 10 นาทีจะหายเอง
curl.exe -s localhost:5179/progress -H "Content-Type: application/json" -d '{\"id\":\"dl\",\"title\":\"Downloading\",\"body\":\"model.bin\",\"progress\":42}'
curl.exe -s localhost:5179/progress -H "Content-Type: application/json" -d '{\"id\":\"dl\",\"dismiss\":true}'

# ตัวจับเวลา (0 = ยกเลิก)
curl.exe -s localhost:5179/timer -H "Content-Type: application/json" -d '{\"seconds\":300}'

# สถานะ AI แบบง่าย: event = working | waiting | done | idle
curl.exe -s localhost:5179/claude -H "Content-Type: application/json" -d '{\"event\":\"working\",\"project\":\"my-agent\",\"message\":\"Thinking...\"}'
```

### ฟิลด์ → ช่อง (slot)

ทุกอย่างที่ส่งมาที่ `/notify` และ `/progress` จะวาดในเทมเพลตเดียวที่ตายตัว ผู้ส่งแค่เติมช่อง (ข้อความ, ไอคอนหรือรูป, สี, ความคืบหน้า) ไม่ได้เลือกขนาด ฟอนต์ หรือเลย์เอาต์เอง แจ้งเตือนจากทุกแอปจึงหน้าตาเหมือนกัน และ payload ที่ผิดก็ทำให้ island พังไม่ได้ (ฟิลด์ที่ชนิดผิดจะถูกมองว่าไม่ได้ส่ง)

- **ย่อ (compact)**: 300 × 36 (กว้าง 360 เมื่อเป็นวงแหวน) มีช่อง 1 · 2 · 4
- **เปิด (open)**: กว้าง 400 สูงตามเนื้อหา 76–140
- **ใหญ่ (large)**: 520 × 260–320 ใช้เมื่อส่ง `hero` หรือ `stats` มา (แถวบน: ไอคอน + ชื่อตรงกลาง, แถวกลาง: ตัวเลข · แถบ · ตัวเลข, แถวล่าง: รูปใหญ่)

| ฟิลด์ | ช่อง | กติกา | ถ้าไม่ส่ง |
|---|---|---|---|
| `title` | 2 ชื่อ | บรรทัดเดียว ยาวเกินจะตัดด้วย … ใช้อีโมจิสีได้ | "Notification" (progress: "Progress") |
| `body` · `message` | 3 เนื้อหา | ไม่เกิน 2 บรรทัด สีรอง แสดงเฉพาะตอนเปิด | ไม่มีช่องนี้ ตอนเปิดจะเตี้ยลง (76) |
| `icon` | 1 ไอคอน | ตัวอักษร Segoe Fluent หรืออีโมจิ 1 ตัว บนวงกลมสี accent (24 ย่อ / 48 เปิด) | ไอคอนกระดิ่ง (progress: ดาวน์โหลด) |
| `image` | 1 ไอคอน | URL, path หรือ data URI ไม่เกิน 5 MB ใช้แทน icon เป็นสี่เหลี่ยมมุมมน (6 ย่อ / 12 เปิด) ครอปให้เต็ม GIF เคลื่อนไหวได้ | ใช้ icon |
| `color` | สี accent | hex ใช้ย้อมสี island และเติมไอคอน ค่า แถบ และเส้นนับถอยหลัง | น้ำเงิน Info `#0A84FF` |
| `progress` | 4 ค่า · 5 แถบ | 0–100 ถึง 100 ไอคอนจะเป็นเครื่องหมายถูกสีเขียวแล้วหายไปใน ~3 วินาที | ไม่มีค่าและแถบ |
| `duration` | 6 นับถอยหลัง | วินาที เส้นหนา 3 px ด้านล่างหดลงจนหมดเวลา (เฉพาะแจ้งเตือน) | 5 วินาที |
| `priority` · `important` | พฤติกรรม | high, urgent, critical, ตัวเลข ≥ 2 หรือ true: โผล่แม้ island ถูกซ่อน เปิดทันที และมีคำว่า "IMPORTANT" เหนือชื่อ | ปกติ: แสดงแบบย่อ เปิดเมื่อชี้เมาส์ |
| `id` · `dismiss` | พฤติกรรม | เฉพาะ progress: id เดิมอัปเดตที่เดิม, `dismiss: true` ลบออก | id "default" |
| `titleImage` (ใหม่) | 2 ชื่อ | โลโก้/ตัวอักษรรูปภาพแทนข้อความชื่อ สูง 16 ตอนย่อ / 22 ตอนเปิด กว้างไม่เกิน 160 ไม่ครอป (ยังควรส่ง `title` ไว้ด้วย ใช้เป็นค่าสำรองและให้โปรแกรมอ่านหน้าจออ่าน) | ข้อความ title |
| `hero` (ใหม่) | 3 รูปใหญ่ | รูปใหญ่ เปิดเลย์เอาต์ใหญ่ (กว้าง 520) ไม่เกิน 440 × 160 ย่อให้พอดี ไม่ครอป (PNG พื้นใสดูดีที่สุด) | เลย์เอาต์ปกติ |
| `stats` (ใหม่) | 7 ตัวเลข | array ใช้แค่ 2 ตัวแรก แต่ละตัวมี `value`, `unit`, `label`, `icon` (ตัวที่ 2 เป็นสี accent) เปิดเลย์เอาต์ใหญ่ | ไม่มี |
| `barIcon` · `progressStyle` (ใหม่) | 5 แถบ | `barIcon`: ตัวอักษรไอคอนหรือรูปเล็กข้างแถบ, `progressStyle`: `"bar"` (ค่าเริ่มต้น) หรือ `"ring"` เป็นวงแหวนตอนย่อ (ค่าอื่นถือเป็น bar) | แถบธรรมดา |

ฟิลด์ใหม่ใช้ได้ทั้ง `/notify` และ `/progress` รูปทุกช่องโหลดแบบเดียวกับ `image` (URL, path, data URI, ไม่เกิน 5 MB) ถ้าโหลดไม่ได้ช่องนั้นจะว่าง แต่ request ยังสำเร็จ

```powershell
# เลย์เอาต์ใหญ่: wordmark แทนชื่อ, รูปใหญ่, ตัวเลข 2 ตัว และวงแหวนตอนย่อ
curl.exe -s localhost:5179/progress -H "Content-Type: application/json" -d '{\"id\":\"ev\",\"title\":\"Charging\",\"image\":\"C:/icons/car.png\",\"titleImage\":\"C:/icons/wordmark.png\",\"hero\":\"C:/pictures/car.png\",\"progress\":45,\"progressStyle\":\"ring\",\"barIcon\":\"\uE945\",\"color\":\"#34C759\",\"stats\":[{\"value\":\"490\",\"unit\":\"km\",\"label\":\"3h left\"},{\"value\":\"45%\",\"label\":\"charged\"}]}'
```

จาก Python / AI agent อื่น:

```python
import requests
requests.post("http://localhost:5179/notify", json={"title": "Agent", "body": "Task finished"})

for i, item in enumerate(items, 1):
    process(item)
    requests.post("http://localhost:5179/progress",
                  json={"id": "batch", "title": "Processing", "body": f"{i}/{len(items)}", "progress": i * 100 / len(items)})
```

Unit test (ไม่ต้องเปิดแอป, รันใน GitHub Actions ทุก push / PR ด้วย):

```
dotnet test tests/DynamicIsland.Tests
```

ทดสอบ API ทั้งหมด (ต้องเปิดแอปไว้ก่อน ใช้แค่ Python standard library):

```powershell
python -m unittest discover -s tests -v
```

## File shelf

ลากไฟล์หรือโฟลเดอร์จาก Explorer มาวางบน island ตัว island จะขยายเป็นที่วางไฟล์ แล้วเก็บไฟล์ไว้บนชั้นวาง
(เก็บแค่ path ไม่ได้คัดลอกไฟล์จริง และยังอยู่หลังปิดแล้วเปิดแอปใหม่ บันทึกใน `%AppData%\DynamicIsland\shelf.json`)

| ทำอะไร | วิธี |
|---|---|
| Copy file (เอาไปวางใน Explorer / แชท) | ปุ่ม 📋 บนไฟล์ หรือ **Copy all** |
| Copy path (เป็นข้อความ) | ปุ่ม 🔗 บนไฟล์ หรือ **Paths** |
| ลากออกไปวางที่อื่น | ลากไฟล์จาก shelf ไปวางในแอปอื่นได้เลย |
| เปิดไฟล์ / เปิดโฟลเดอร์ | ดับเบิลคลิกที่ไฟล์ / ปุ่ม 📂 |
| ลบออกจาก shelf / ล้างทั้งหมด | ปุ่ม ✕ / **Clear** (ไฟล์จริงไม่ถูกลบ) |

เปิด shelf ได้จากปุ่มโฟลเดอร์ในแถบคลิกขวา หรือชี้ที่ pill "N files" ไฟล์ที่ถูกย้าย/ลบไปแล้วจะหายจาก shelf เอง
ตั้งค่าได้ใน Settings → File shelf

## Downloads

ตอนดาวน์โหลดไฟล์จากเบราว์เซอร์ island จะแสดงชื่อไฟล์ ขนาดที่โหลดมาแล้ว และความเร็ว
เบราว์เซอร์ไม่บอกขนาดไฟล์ทั้งหมด แถบเลยเป็นแบบวิ่งไปเรื่อยๆ แทน % พอโหลดเสร็จจะขึ้น "Downloaded" สีเขียว

- ดูไฟล์ชั่วคราวในโฟลเดอร์ Downloads: `.crdownload` (Chrome, Edge, Brave), `.part` (Firefox), `.partial`, `.opdownload`
- ถ้าเบราว์เซอร์ตั้งให้เซฟไปโฟลเดอร์อื่น จะไม่เห็นการดาวน์โหลดนั้น
- Settings → Downloads ปิดได้ และตั้งให้ไฟล์ที่โหลดเสร็จเข้า File shelf อัตโนมัติได้

## Claude Code integration

คัดลอกบล็อก `hooks` จาก [`hooks/claude-settings.json`](hooks/claude-settings.json) ไปใส่ใน `~/.claude/settings.json`
(ถ้ามี `hooks` อยู่แล้ว ให้รวมเข้าด้วยกัน) hook จะส่ง JSON ของ Claude Code ไปที่ island ตรงๆ:

| Hook | Island |
|---|---|
| `UserPromptSubmit` | ✳ Working + เวลาที่ผ่านไป |
| `PreToolUse` | "Running Bash" ฯลฯ |
| `Notification` | เด้ง "Claude needs you" (รออนุญาต / รอ input) |
| `Stop` | เด้ง "Claude finished" |
| `SessionEnd` | ลบออก |

แต่ละ session แสดงแยกกัน ถ้า island ไม่ได้เปิดอยู่ `curl` จะ fail เงียบๆ และไม่ block Claude

## Theme

ปรับหน้าตา island ได้ที่ Settings → Appearance เปลี่ยนแล้วเห็นผลบน island ทันที และมีตัวอย่าง notch แบบสดๆ
อยู่บนสุดของหน้า (หน้าต่าง Settings ยังเป็นสีเดิม)

| Preset | หน้าตา |
|---|---|
| Black | ดำทึบแบบเดิม (ค่าเริ่มต้น) |
| Glass | กระจกฝ้าโปร่งแสงแบบ iOS มีขอบแสงและไฮไลต์ด้านบน |
| Light glass | กระจกฝ้าสีขาว ตัวหนังสือเข้ม |
| Graphite | เทาเข้มแบบ iOS |
| Light | พื้นสว่าง ตัวหนังสือเข้ม |
| Midnight | ไล่สีน้ำเงินเข้ม |
| Aurora | mesh gradient สีหม่นที่ค่อยๆ ไหลไปเรื่อยๆ |
| Sunset | ไล่สีม่วงอมชมพูตอนพลบค่ำ |
| Custom | ค่าที่ปรับเอง |

- **Activity colours:** ย้อมสี island ตามสิ่งที่แสดงอยู่ (เพลงใช้สีจากปกอัลบั้ม, timer สีส้ม ฯลฯ) เปิดอยู่เป็นค่าเริ่มต้น
- **Colour strength:** ความเข้มของสีที่ย้อม 0–100% (ค่าเริ่มต้น 40%)

สองอย่างนี้ไม่ได้เป็นส่วนของ preset แก้แล้ว preset ไม่กลายเป็น Custom

ปรับเองได้ (แก้ค่าในกลุ่มนี้แล้ว preset จะกลายเป็น Custom):
- **Effect:** Solid, Gradient (ไล่ 2 สีและเลือกมุมได้), Mesh (ไล่ 4 สีที่เลือกเอง), Glass
- **สีพื้นและความโปร่งใส:** 30–100%
- **สีเคลื่อนไหว:** Gradient จะหมุน ส่วน Mesh จะลอยไปมาโดยไม่วนซ้ำ ปรับความเร็วได้
- **Mossy texture:** ลายเกรนบนพื้น ปรับความเข้มได้
- **สี accent:** ใช้กับ Claude Code และแจ้งเตือนอัปเดต (หรือใช้สี accent ของ Windows) ส่วนสีเขียว / ส้ม / แดง ปรับแยกได้
  สีอื่นๆ ของกิจกรรมไม่ได้มาจาก accent: ดาวน์โหลดเป็นสีฟ้าอมเขียว, timer ใช้สีส้มที่ตั้งไว้, `POST /notify` / `/progress` ที่ไม่ส่ง `color` เป็นสีน้ำเงิน

ปรับได้โดยไม่เปลี่ยน preset:
- **ขนาด island:** 80–130%
- **ความมนของมุม:** รัศมีมุมล่างของ notch ตอนขยาย (ค่าเริ่มต้น 28)
- **ฟอนต์:** เลือกจากรายการ หรือพิมพ์ชื่อฟอนต์ที่มีในเครื่อง

ตัวเลือกละเอียด (สี gradient / mesh, ลายเกรน, สีเขียว / ส้ม / แดง) อยู่ใต้ **Show advanced** ที่มุมล่างซ้ายของ Settings

สีตัวหนังสือเลือกจาก contrast ratio กับพื้นจริง (ตัวหนังสือเข้มหรือขาว แล้วแต่อันไหนอ่านง่ายกว่า)
และสี accent บน island จะถูกปรับให้อ่านออกอย่างน้อย 3:1 เสมอ โดยยังคงโทนสีเดิมไว้

**Glass** ไม่ใช่การเบลอฉากหลังจริง: บน Windows 11 25H2 API เบลอทั้งสองแบบของ Windows วาดเป็นกล่องสีทึบ
ทับทั้งหน้าต่าง overlay อย่าง island (ตัวเดิมที่ชื่อ Acrylic เลยมีกล่องดำ) ตอนนี้จึงเป็นกระจกฝ้าโปร่งแสงแทน

## Settings

ค่าทั้งหมดเก็บที่ `%AppData%\DynamicIsland\settings.json` (แยก key ตามระบบ) และมีผลทันทีโดยไม่ต้องรีสตาร์ท
ยกเว้น port / เปิด-ปิด API ถ้าไฟล์เสีย แอปจะเริ่มด้วยค่า default และเก็บไฟล์เดิมไว้เป็น `settings.json.bak`

### เพิ่มหน้า settings ให้ระบบใหม่

1. เพิ่ม model ใน `Core/Settings/Sections.cs` (`static string SectionId` + property พร้อมค่า default)
2. สร้าง `Settings/Sections/XxxSection.cs` สืบจาก `SettingsSection<XxxSettings>` แล้ว `yield return` รายการ
   `Toggle(...)`, `Number(...)`, `NumberList(...)` หรือ `InfoItem` / `ActionItem` / `CustomItem`
   (ใส่ `primary: true` ใน toggle หลักของระบบเพื่อให้ไปอยู่ที่หัวกลุ่ม และห่อรายการที่เป็นการปรับละเอียดด้วย
   `Advanced(...)` เพื่อให้แสดงเฉพาะตอนเปิด Show advanced)
3. ใส่ section ลงในหน้าที่เหมาะสมใน `SettingsRegistry` ที่ `App.OnStartup`
   (General, Appearance, Activities หรือ About ระบบที่แสดงบน island ให้อยู่ใน Activities)
4. ใน provider อ่านค่าด้วย `settings.Get<XxxSettings>()` และฟัง `settings.Changed` ถ้าต้องตอบสนองทันที

ไม่ต้องเขียน XAML เพิ่ม หน้าต่าง Settings สร้าง UI จากรายการเหล่านี้ให้เอง

## ข้อจำกัด

- ยังอ่านแจ้งเตือน toast ของแอปอื่นไม่ได้ (Windows กำหนดให้แอปต้องมี package identity / MSIX)
- แสดงเฉพาะบนจอหลัก
