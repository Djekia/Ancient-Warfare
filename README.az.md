<div align="center">

![Ancient Warfare](Assets/Resources/Menu/roman-empire-bg.jpg)

# ⚔ Ancient Warfare

**Unity 6 ilə sıfırdan hazırlanmış, Total War üslublu real vaxt taktika oyunu — səkkiz qədim fraksiya, mühasirə döyüşləri, düşünən komandan süni intellekti və LAN çoxnəfərliliyi.**

![Unity](https://img.shields.io/badge/Unity-6000.6.8f1-000000?logo=unity&logoColor=white)
![Version](https://img.shields.io/badge/version-2.4-c0392b)
![Tests](https://img.shields.io/badge/tests-281%20EditMode%20%C2%B7%20117%20PlayMode-2e7d32)
![Languages](https://img.shields.io/badge/languages-EN%20%C2%B7%20RU%20%C2%B7%20AZ-1f6feb)
![Platform](https://img.shields.io/badge/platform-Windows-555)

</div>

---

## Haqqında

**Ancient Warfare** *Rome: Total War* və *Rome II* ruhunda hazırlanmış, müstəqil, yalnız döyüşlərə yönələn RTS oyunudur. Səkkiz qədim dövlətdən birini seçin, ordunuzu onun bölmələrindən qurun, 400 × 400 m döyüş meydanında komandan süni intellektinə qarşı real vaxtda döyüşün — və ya dostunuzla LAN üzərindən oynayın.

Oyun data-yönümlü C# simulyasiyasıdır: yüzlərlə fərdi əsgər sabit 20 Hz tezliyində simulyasiya olunur, GPU instanslaşdırması ilə çəkilir və deterministik toxumlanmış RNG ilə idarə edilir. Hər əsgər üçün ayrıca GameObject və fizika mühərriki yoxdur.

## Əsas xüsusiyyətlər

- **8 fraksiya** — Roma, Qalliya, Karfagen, Yunanıstan, Epir, Selevkilər, Parfiya və Ptolemey Misiri. Hər birinin bayrağı, rəng palitrası, bölmə siyahısı, ordu presetləri və poza ilə hazırlanmış bölmə modelləri var.
- **16 döyüş meydanı** — açıq düzənliklər, meşələr, səhralar, çaylar, meşəlik vadi, səhra forpostu, tarixi meydanlar (Kann, Zama, Qavqamela), təpə qalası, divarlı şəhərlər və dağ keçidi.
- **Şəhər mühasirəsi** — piyada əsgərlərin idarə etdiyi döyüş qoçları, bütöv → zədələnmiş → kritik → yarılmış qapı bütövlüyü, hücum edən qoşunlara atəş açan divar qüllələri, divar qarnizonları və testudo örtüyü.
- **Real vaxt taktikası** — düzülüşlər (xətt, falanqa, kvadrat, kolon, testudo…), hərəkət / hücum / toparlanma əmrləri, en və istiqamətin siçanla seçilməsi, qrup qısayolları, veteranlıq, yorğunluq, atəş altında birlik və süvari hücumlarına qarşı nizə hazırlığı.
- **Mənəviyyat və komandanlıq** — ordu mənəviyyatı ehtiyatı, generalın ölümündən yaranan sarsıntı, qaçış və toparlanma, hər döyüşdə bir generalın toparlanma əmri.
- **Komandan süni intellekti** — plan seçir (Hold, Advance, Flank, Assault), ehtiyat saxlayır, yorulmuş düzülüşləri dəyişir, yüksək çətinlikdə mərmi zonalarından yayınır və çətinlik artdıqca daha tez reaksiya verir.
- **Hava və günün vaxtı** — palçıq yürüşü yavaşladır, külək mərmilərin xəttini dəyişir, saat görmə məsafəsini qısaldır.
- **LAN çoxnəfərliliyi** — fraksiya və preset seçimi olan TCP 7777 host/join lobbi, deterministik lockstep (10 Hz gedişlər, 2 gedişlik giriş buferi) və vəziyyət heşləri ilə desinxronizasiya aşkarlanması.
- **Üç dil** — English, Русский, Azərbaycanca.
- **Modlara uyğun məlumat** — balans dəyişiklikləri (`balance_overrides.json`) və saxlanmış ordu tərkibləri (`army_compositions.json`) yenidən yığma tələb etmədən yüklənir.

## Ekran görüntüləri

<p align="center">
  <img src="Assets/Resources/MapPreviews/cannae.png" width="49%" alt="Cannae — open field">
  <img src="Assets/Resources/MapPreviews/walledcity.png" width="49%" alt="Walled city — siege">
  <img src="Assets/Resources/MapPreviews/gaugamela.png" width="49%" alt="Gaugamela">
  <img src="Assets/Resources/MapPreviews/mountainpass.png" width="49%" alt="Mountain pass">
</p>

*Döyüş meydanı önizləmələri — hər xəritə Custom Battle seçimində istifadə olunan hazır ümumi görünüş şəkli ilə birlikdə gəlir.*

## Döyüşdə idarəetmə

| Əməl | Giriş |
|---|---|
| Kameranı sürüşdürmək | `W A S D` / ox düymələri (`Shift` = sürətli), orta siçan düyməsi ilə sürükləmə |
| Yaxınlaşdırmaq | Siçan çarxı |
| Kameranı döndərmək | `Q` / `E`, orta düymə ilə sürükləmə (sərbəst kamera) |
| Kameranı qaldırmaq / endirmək · əymək | `X` / `Z` · `V` / `C` |
| Düzülüş seçmək / çərçivə ilə seçmək | Sol klik / sol düymə ilə sürükləmə (`Shift` əlavə edir) |
| Dost düzülüşləri arasında keçmək | `Tab` və ya `.` `,` |
| Hərəkət / hücum | Sağ klik (sağ düymə ilə sürükləmə = en və istiqamət, saxlamaq = təyinat önizləməsi) |
| Qrupları saxlamaq / çağırmaq | `Ctrl+1–9` / `1–9` (iki dəfə basmaq kameranı çağırır və fokuslayır) |
| Generala / seçimə keçmək | `Home` / `End` |
| Geriyə çevrilmək · əmrləri ləğv etmək | `J` · `Backspace` |
| Son döyüş hadisəsinə keçmək | `N` |

Kamera üslubları: *Standard* (yaxınlaşdırma yerə doğru əyilir, Rome II üslubu) və *Classic Total War* (meyli əl ilə idarə etmə). **Settings → Controls** bölməsində hər şeyin düyməsini dəyişmək mümkündür; oyundaxili təlimatda bütün düymələr göstərilir.

## Başlamaq

**Tələblər:** Unity **6000.6.8f1** (Unity 6) və Windows build support. Repozitoriya yalnız mənbə kodudur — hazır oyun (`Build/`) commit edilmir.

1. Repozitoriyanı klonlayın və qovluğu Unity Hub-da açın.
2. `Assets/Scenes/Battle.unity` səhnəsini açıb **Play** düyməsinə basın — əsas menyu, Custom Battle, yerləşdirmə və canlı döyüş həmin səhnədən işləyir.
3. Yığmaq üçün: *File → Build Profiles → Windows*, çıxış yolunu `Build/AncientWarfare.exe` seçin; `Play Ancient Warfare.bat` faylı oyunu bir kliklə başladır.

**Testlər:** 281 EditMode + 117 PlayMode testi var — onları Unity Test Runner-də və ya [`docs/AI_ONBOARDING.md`](docs/AI_ONBOARDING.md#verification-windows--git-bash) içindəki CLI əmrləri ilə işə salın.

## Necə hazırlanıb

| Lay | Rol |
|---|---|
| `Assets/Data` | Məlumat tərifləri və kataloqlar — fraksiyalar, bölmələr, döyüş meydanları, lokallaşdırma |
| `Assets/Sim` | Saf C# döyüş simulyasiyası: əsgərlər, düzülüşlər, döyüş, mərmilər, mənəviyyat, AI, naviqasiya, relyef |
| `Assets/Presentation` | Səhnə tərəfi render və giriş: GPU-instanslaşdırılmış əsgərlər, relyef, kamera, döyüş hadisələri lentı |
| `Assets/UI` | IMGUI görünüşləri: əsas menyu, HUD, minimap, ordu qurucusu, çoxnəfərli lobbi, nəticələr |
| `Assets/Tests` | EditMode + PlayMode test dəstləri |

- **Sabit 20 Hz tezliyi**, renderdən ayrıdır; renderer əvvəlki və cari əsgər mövqeləri arasında interpolasiya edir.
- **Strukturlaşdırılmış əsgər massivi** tombstone ölümləri və sabit indekslərlə işləyir; qonşu sorğuları üçün məkan heş cədvəlləri və ayrılmasız A* naviqasiyası istifadə olunur.
- **GPU instanslaşdırması** (`Graphics.DrawMeshInstanced`) poza ilə hazırlanmış bölmə modellərindən istifadə edir — hər əsgər üçün ayrıca renderer yoxdur.
- **Deterministik toxumlanmış RNG** axınları (SplitMix64) eyni toxum və girişlə eyni döyüşü təkrar edir. Bu, lockstep çoxnəfərliliyini və balans harness-ini mümkün edir.
- **Assembly sərhədləri** — `Data → Sim → Presentation → UI`, `.asmdef` faylları ilə bir istiqamətli saxlanılır.

## Sənədlər

- [`docs/DESIGN_SPEC.md`](docs/DESIGN_SPEC.md) — vizyon, arxitektura və yol xəritəsi
- [`docs/INTERFACE_CONTRACT.md`](docs/INTERFACE_CONTRACT.md) — laylar arasındakı API müqavilələri
- [`docs/AI_ONBOARDING.md`](docs/AI_ONBOARDING.md) — yığma, test və yoxlama əmrləri
- [`docs/UNIT_KITS.md`](docs/UNIT_KITS.md) — bölmə modeli prosesi
- [`docs/FILE_GUIDE.md`](docs/FILE_GUIDE.md) — hər faylın yerləşdiyi yer
- [`CHANGELOG.md`](CHANGELOG.md) — buraxılış tarixçəsi (cari: **2.4**)

## Lisenziya

[MIT](LICENSE) © 2026 Celil Qafarzade — istifadə etmək, fork etmək və üzərində işləmək sərbəstdir.
