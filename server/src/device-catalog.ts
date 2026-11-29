/** Phone / tablet brand → model catalog for intake dropdowns. */

export type DeviceCatalog = {
  brands: { name: string; models: string[] }[];
  intakeTests: { id: string; label: string }[];
  photoRequirements: { kind: string; label: string; required: boolean }[];
  repairGuideAud: { fault: string; labourFrom: number; labourTo: number; note: string }[];
};

const applePhones = [
  "iPhone 16 Pro Max", "iPhone 16 Pro", "iPhone 16 Plus", "iPhone 16", "iPhone 16e",
  "iPhone 15 Pro Max", "iPhone 15 Pro", "iPhone 15 Plus", "iPhone 15",
  "iPhone 14 Pro Max", "iPhone 14 Pro", "iPhone 14 Plus", "iPhone 14",
  "iPhone 13 Pro Max", "iPhone 13 Pro", "iPhone 13", "iPhone 13 mini",
  "iPhone 12 Pro Max", "iPhone 12 Pro", "iPhone 12", "iPhone 12 mini",
  "iPhone 11 Pro Max", "iPhone 11 Pro", "iPhone 11",
  "iPhone XS Max", "iPhone XS", "iPhone XR", "iPhone X",
  "iPhone 8 Plus", "iPhone 8", "iPhone 7 Plus", "iPhone 7",
  "iPhone SE (3rd gen)", "iPhone SE (2nd gen)", "iPhone SE (1st gen)",
  "iPhone 6s Plus", "iPhone 6s", "Other Apple iPhone",
];

const appleTablets = [
  "iPad Pro 13\" (M4)", "iPad Pro 11\" (M4)", "iPad Pro 12.9\" (6th)", "iPad Pro 11\" (4th)",
  "iPad Air 13\" (M2)", "iPad Air 11\" (M2)", "iPad Air (5th)", "iPad Air (4th)",
  "iPad (10th)", "iPad (9th)", "iPad mini (6th)", "iPad mini (5th)", "Other Apple iPad",
];

const samsungPhones = [
  "Galaxy S25 Ultra", "Galaxy S25+", "Galaxy S25",
  "Galaxy S24 Ultra", "Galaxy S24+", "Galaxy S24", "Galaxy S24 FE",
  "Galaxy S23 Ultra", "Galaxy S23+", "Galaxy S23", "Galaxy S23 FE",
  "Galaxy S22 Ultra", "Galaxy S22+", "Galaxy S22",
  "Galaxy S21 Ultra", "Galaxy S21+", "Galaxy S21", "Galaxy S21 FE",
  "Galaxy S20 Ultra", "Galaxy S20+", "Galaxy S20", "Galaxy S20 FE",
  "Galaxy Z Fold6", "Galaxy Z Fold5", "Galaxy Z Fold4", "Galaxy Z Fold3",
  "Galaxy Z Flip6", "Galaxy Z Flip5", "Galaxy Z Flip4", "Galaxy Z Flip3",
  "Galaxy A55", "Galaxy A54", "Galaxy A53", "Galaxy A35", "Galaxy A34", "Galaxy A25", "Galaxy A15", "Galaxy A14",
  "Galaxy A73", "Galaxy A72", "Galaxy A52", "Galaxy A32", "Galaxy A13", "Galaxy A12",
  "Galaxy Note 20 Ultra", "Galaxy Note 20", "Galaxy Note 10+", "Galaxy Note 10",
  "Other Samsung phone",
];

const googlePhones = [
  "Pixel 9 Pro XL", "Pixel 9 Pro", "Pixel 9 Pro Fold", "Pixel 9", "Pixel 9a",
  "Pixel 8 Pro", "Pixel 8", "Pixel 8a",
  "Pixel 7 Pro", "Pixel 7", "Pixel 7a",
  "Pixel 6 Pro", "Pixel 6", "Pixel 6a",
  "Pixel 5", "Pixel 4a", "Pixel 4 XL", "Pixel 4",
  "Other Google Pixel",
];

const oppoPhones = [
  "Find X8 Pro", "Find X8", "Find X7 Ultra", "Find X7", "Find X6 Pro", "Find X5 Pro", "Find X5",
  "Reno13 Pro", "Reno13", "Reno12 Pro", "Reno12", "Reno11 Pro", "Reno11", "Reno10 Pro", "Reno10",
  "A98", "A78", "A77", "A60", "A58", "A57", "A38", "A18", "Other Oppo",
];

const xiaomiPhones = [
  "Xiaomi 15 Ultra", "Xiaomi 15", "Xiaomi 14 Ultra", "Xiaomi 14", "Xiaomi 13T Pro", "Xiaomi 13T", "Xiaomi 13 Pro", "Xiaomi 13",
  "Redmi Note 14 Pro+", "Redmi Note 14 Pro", "Redmi Note 14", "Redmi Note 13 Pro+", "Redmi Note 13 Pro", "Redmi Note 13",
  "Redmi Note 12 Pro+", "Redmi Note 12 Pro", "Redmi Note 12", "Redmi 13C", "Redmi 12", "Redmi A3",
  "POCO F6 Pro", "POCO F6", "POCO X6 Pro", "POCO X6", "POCO M6 Pro", "POCO M6",
  "Other Xiaomi / Redmi / POCO",
];

const huaweiPhones = [
  "Pura 70 Ultra", "Pura 70 Pro", "Pura 70", "Mate 60 Pro", "Mate 60", "Mate 50 Pro", "Mate 50",
  "P60 Pro", "P60", "P50 Pro", "P50", "nova 12", "nova 11", "nova 10", "Other Huawei",
];

const honorPhones = [
  "Magic7 Pro", "Magic7", "Magic6 Pro", "Magic6", "Magic V3", "Magic V2",
  "Honor 200 Pro", "Honor 200", "Honor 90", "Honor X9b", "Honor X8b", "Other Honor",
];

const oneplusPhones = [
  "OnePlus 13", "OnePlus 12", "OnePlus 11", "OnePlus 10 Pro", "OnePlus 10T",
  "OnePlus Nord 4", "OnePlus Nord 3", "OnePlus Nord CE4", "OnePlus Nord CE3", "Other OnePlus",
];

const motorolaPhones = [
  "Edge 50 Ultra", "Edge 50 Pro", "Edge 50 Fusion", "Edge 40 Pro", "Edge 40",
  "Razr 50 Ultra", "Razr 50", "Razr 40 Ultra", "Razr 40",
  "Moto G85", "Moto G75", "Moto G54", "Moto G34", "Moto G24", "Moto G14", "Other Motorola",
];

const nokiaPhones = [
  "Nokia G42", "Nokia G22", "Nokia G21", "Nokia X30", "Nokia XR21", "Nokia C32", "Nokia C22", "Other Nokia",
];

const sonyPhones = [
  "Xperia 1 VI", "Xperia 1 V", "Xperia 5 V", "Xperia 10 VI", "Xperia 10 V", "Other Sony Xperia",
];

const vivoPhones = [
  "X200 Pro", "X200", "X100 Pro", "X100", "V40", "V30", "Y36", "Y28", "Y18", "Other Vivo",
];

const realmePhones = [
  "GT 6", "GT Neo 6", "12 Pro+", "12 Pro", "12", "11 Pro+", "11", "C67", "C55", "Other Realme",
];

const asusPhones = ["ROG Phone 8 Pro", "ROG Phone 8", "ROG Phone 7", "Zenfone 11 Ultra", "Zenfone 10", "Other ASUS"];

const nothingPhones = ["Nothing Phone (2a)", "Nothing Phone (2)", "Nothing Phone (1)", "Other Nothing"];

const microsoftDevices = ["Surface Pro 11", "Surface Pro 9", "Surface Laptop 7", "Surface Go 4", "Other Microsoft"];

const lenovoDevices = ["ThinkPad X1 Carbon", "ThinkPad T14", "Yoga 9i", "IdeaPad Slim 5", "Other Lenovo"];
const hpDevices = ["Spectre x360", "Envy x360", "Pavilion", "EliteBook", "Other HP"];
const dellDevices = ["XPS 15", "XPS 13", "Latitude 7440", "Inspiron 15", "Other Dell"];
const acerDevices = ["Swift Go", "Aspire 5", "Predator Helios", "Other Acer"];
const asusLaptops = ["Zenbook 14", "Vivobook 15", "ROG Zephyrus", "TUF Gaming", "Other ASUS laptop"];

export const DEVICE_CATALOG: DeviceCatalog = {
  brands: [
    { name: "Apple", models: [...applePhones, ...appleTablets] },
    { name: "Samsung", models: samsungPhones },
    { name: "Google", models: googlePhones },
    { name: "Oppo", models: oppoPhones },
    { name: "Xiaomi", models: xiaomiPhones },
    { name: "Huawei", models: huaweiPhones },
    { name: "Honor", models: honorPhones },
    { name: "OnePlus", models: oneplusPhones },
    { name: "Motorola", models: motorolaPhones },
    { name: "Nokia", models: nokiaPhones },
    { name: "Sony", models: sonyPhones },
    { name: "Vivo", models: vivoPhones },
    { name: "Realme", models: realmePhones },
    { name: "ASUS", models: [...asusPhones, ...asusLaptops] },
    { name: "Nothing", models: nothingPhones },
    { name: "Microsoft", models: microsoftDevices },
    { name: "Lenovo", models: lenovoDevices },
    { name: "HP", models: hpDevices },
    { name: "Dell", models: dellDevices },
    { name: "Acer", models: acerDevices },
    { name: "Other", models: ["Other / unknown model"] },
  ],
  intakeTests: [
    { id: "power", label: "Powers on" },
    { id: "display", label: "Display (no lines / dead pixels)" },
    { id: "touch", label: "Touch / digitizer" },
    { id: "face_id", label: "Face ID / Touch ID / fingerprint" },
    { id: "front_cam", label: "Front camera" },
    { id: "rear_cam", label: "Rear camera(s)" },
    { id: "mic", label: "Microphone" },
    { id: "earpiece", label: "Earpiece speaker" },
    { id: "loudspeaker", label: "Loudspeaker" },
    { id: "wifi", label: "Wi‑Fi" },
    { id: "cellular", label: "Cellular / signal" },
    { id: "bluetooth", label: "Bluetooth" },
    { id: "charge", label: "Charges when plugged in" },
    { id: "buttons", label: "Buttons (power / volume / mute)" },
    { id: "vibrate", label: "Vibration motor" },
    { id: "sensors", label: "Proximity / True Tone / sensors" },
    { id: "liquid", label: "No liquid damage indicators" },
    { id: "ports", label: "Ports clean / undamaged" },
  ],
  photoRequirements: [
    { kind: "front", label: "Front of device", required: true },
    { kind: "back", label: "Back of device", required: true },
    { kind: "damage", label: "Damage close-up", required: true },
    { kind: "imei", label: "IMEI / serial label (Settings or tray)", required: false },
  ],
  repairGuideAud: [
    { fault: "Screen / OLED", labourFrom: 80, labourTo: 180, note: "Part cost on top — Soft OLED cheaper than Soft OLED+frame" },
    { fault: "Battery", labourFrom: 60, labourTo: 120, note: "OEM-quality packs; include adhesive & sealing" },
    { fault: "Charge port", labourFrom: 70, labourTo: 150, note: "Flex or board-level — confirm after teardown" },
    { fault: "Back glass", labourFrom: 70, labourTo: 140, note: "Laser / heat method; camera glass separate" },
    { fault: "Camera", labourFrom: 60, labourTo: 160, note: "Module + alignment; Face ID may need donor" },
    { fault: "Speaker / mic", labourFrom: 50, labourTo: 110, note: "Often flex or mesh clean first" },
    { fault: "Liquid damage", labourFrom: 90, labourTo: 250, note: "Diagnostic first — quote after ultrasonic / board inspect" },
    { fault: "No power / board", labourFrom: 120, labourTo: 350, note: "Microsoldering — deposit recommended" },
    { fault: "Software / data", labourFrom: 40, labourTo: 100, note: "Backup disclaimer required" },
  ],
};

export function getDeviceCatalog(): DeviceCatalog {
  return DEVICE_CATALOG;
}
