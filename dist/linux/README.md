# PC Butler for Linux

[العربية في الأسفل](#التثبيت-على-لينكس)

Two files, both 64-bit (x86-64) and self-contained: nothing else (no .NET) has to be installed.

| File | For |
|---|---|
| [`pcbutler_<version>_amd64.deb`](.) | Ubuntu, Debian, Linux Mint, Pop!_OS, Zorin and other Debian-based systems |
| [`PCButler-linux-x64.tar.gz`](PCButler-linux-x64.tar.gz) | Any other distribution: Fedora, openSUSE, Arch, Manjaro… |

It needs a desktop (X11, or Wayland with XWayland, which GNOME and KDE have by default).

## Ubuntu, Debian, Mint

Download the `.deb` file from this folder, then either double-click it and press **Install**, or in a terminal:

```
sudo apt install ./pcbutler_*_amd64.deb
```

PC Butler is then in the applications menu. Remove it with `sudo apt remove pcbutler`.

## Fedora (KDE or GNOME), openSUSE, Arch and others

1. Download and unpack:
   ```
   cd ~/Downloads
   curl -LO https://github.com/hmodymac8-droid/PC-Butler/raw/main/dist/linux/PCButler-linux-x64.tar.gz
   tar -xzf PCButler-linux-x64.tar.gz
   mkdir -p ~/.local/opt && mv PCButler ~/.local/opt/
   ```
2. The libraries it uses are nearly always there already. If it does not start, install them:
   - Fedora: `sudo dnf install libicu fontconfig libX11 libICE libSM`
   - Arch / Manjaro: `sudo pacman -S icu fontconfig libx11 libice libsm`
3. Start it: `~/.local/opt/PCButler/pcbutler`
4. To have it in the applications menu:
   ```
   mkdir -p ~/.local/share/applications
   cat > ~/.local/share/applications/pcbutler.desktop <<END
   [Desktop Entry]
   Type=Application
   Name=PC Butler
   Exec=$HOME/.local/opt/PCButler/pcbutler
   Icon=$HOME/.local/opt/PCButler/pcbutler.png
   Categories=Utility;
   END
   ```

Remove it with `rm -rf ~/.local/opt/PCButler ~/.local/share/applications/pcbutler.desktop`. Settings, history and the vault are in `~/.config/PCButler`.

## Courier and the firewall

Courier finds devices on the same network over UDP port 47391; the transfers themselves use a port it picks each time. Ubuntu has no firewall switched on by default, and Fedora's default zone already allows these ports. If you set a stricter firewall and devices on the network are not found, open the search port, for example on Fedora:

```
sudo firewall-cmd --permanent --add-port=47391/udp && sudo firewall-cmd --reload
```

Over the internet, devices are found by their six-digit ID without any port to open.

---

<div dir="rtl">

## التثبيت على لينكس

ملفان، الاثنين 64 بت وكاملين: ما يحتاج تثبّت أي شي ثاني (ولا ‎.NET).

- ملف **‎.deb**: لأوبونتو وديبيان ولينكس منت وباقي التوزيعات المبنية على ديبيان.
- ملف **PCButler-linux-x64.tar.gz**: لأي توزيعة ثانية، مثل فيدورا وأوبن سوزي وآرك ومانجارو.

يحتاج سطح مكتب (X11، أو Wayland مع XWayland، وهذا موجود افتراضيًا في GNOME وKDE).

### أوبونتو وديبيان ومنت

نزّل ملف ‎.deb من هذا المجلد، وبعدها اضغط عليه مرتين واختر **تثبيت**، أو من الطرفية:

</div>

```
sudo apt install ./pcbutler_*_amd64.deb
```

<div dir="rtl">

بعدها تلقاه في قائمة البرامج. وللحذف: `sudo apt remove pcbutler`.

### فيدورا (KDE أو GNOME) وباقي التوزيعات

١. التحميل والفك:

</div>

```
cd ~/Downloads
curl -LO https://github.com/hmodymac8-droid/PC-Butler/raw/main/dist/linux/PCButler-linux-x64.tar.gz
tar -xzf PCButler-linux-x64.tar.gz
mkdir -p ~/.local/opt && mv PCButler ~/.local/opt/
```

<div dir="rtl">

٢. المكتبات اللي يحتاجها غالبًا موجودة. ولو ما اشتغل، ثبّتها (أوامر كل توزيعة في القسم الإنجليزي فوق). في فيدورا:

</div>

```
sudo dnf install libicu fontconfig libX11 libICE libSM
```

<div dir="rtl">

٣. التشغيل:

</div>

```
~/.local/opt/PCButler/pcbutler
```

<div dir="rtl">

٤. عشان يطلع في قائمة البرامج، انسخ أوامر الخطوة 4 من القسم الإنجليزي فوق.

للحذف: `rm -rf ~/.local/opt/PCButler ~/.local/share/applications/pcbutler.desktop`. الإعدادات والسجل والخزنة محفوظة في `‎~/.config/PCButler`.

### الساعي وجدار الحماية

الساعي يدوّر على الأجهزة اللي على نفس الشبكة عن طريق منفذ UDP رقم 47391. أوبونتو ما يشغّل جدار حماية افتراضيًا، وفيدورا يسمح بالمنفذ افتراضيًا. ولو شددت جدار الحماية وما لقيت أجهزة الشبكة، افتح المنفذ (مثال فيدورا):

</div>

```
sudo firewall-cmd --permanent --add-port=47391/udp && sudo firewall-cmd --reload
```

<div dir="rtl">

وعبر الإنترنت، الأجهزة تتصل ببعض بالمعرّف اللي من ست أرقام، وما يحتاج تفتح أي منفذ.

</div>
