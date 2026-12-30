<p align="center"><img src="docs/logo.svg" width="150" alt="Phonix Phone logo, a phoenix"></p>
<h1 align="center">Phonix Phone: revive an old, slow Android phone</h1>
<p align="center"><b>A second life for old phones.</b> &nbsp;·&nbsp; By <a href="https://github.com/nvtuehcmus">nvtuehcmus</a> &nbsp;·&nbsp; <a href="README.md">Tiếng Việt</a></p>

Is your old phone too slow to use? Phonix Phone **revives an old Android phone** by replacing the heavy stock software with **LineageOS**, a lighter Android. Free and open source.

Installing a custom ROM usually means finding the right build, installing drivers and typing commands. Here you open one file and plug in the cable. The installer detects the phone, downloads the right driver and firmware, and shows every key press with pictures.

It works on the **Samsung Galaxy A03s (SM-A037F)** for now. With any other phone it only looks, tells you, and changes nothing.

The installer is in Vietnamese for now.

## Download Phonix-Phone-Setup.exe

**The installer is not published yet.** It still has to pass a full run on a real phone. When it does, it will be on the [releases page](../../releases).

1. Open the file on a Windows 10 or 11 PC.
2. Plug in the phone with a USB cable.
3. The installer recognises the phone, says what you gain and lose, and then you follow the pictures.

Windows may show "Windows protected your PC" because the file is not code-signed. If you downloaded it from this page, choose **More info**, then **Run anyway**. The SHA-256 is on the download page if you want to check it.

| | |
|---|---|
| ![Phonix Phone installer, revives an old phone with LineageOS](docs/hoi-sinh-dien-thoai-cu.png) | ![The installer detects a Samsung Galaxy A03s](docs/tu-nhan-may-galaxy-a03s.png) |
| ![Which key to press to unlock the Galaxy A03s bootloader](docs/mo-khoa-bootloader-galaxy-a03s.png) | ![LineageOS is installed and the old phone is alive again](docs/cai-xong-lineageos-galaxy-a03s.png) |

## Which phones work

| Phone | Can it be revived |
|---|---|
| Samsung Galaxy A03s (SM-A037F) on A037FXXS8CYE1 | Yes |
| Any other phone | Not yet |

If your Galaxy A03s is on an older build, update it first in **Settings → Software update**.

The installer only accepts models that were tried on a real phone, because the wrong image leaves a phone that does not start. For other phones, see the [official LineageOS device list](https://wiki.lineageos.org/devices/).

## LineageOS on the Samsung Galaxy A03s (SM-A037F)

LineageOS has no official build for this phone. The installer combines the generic LineageOS 21 image (GSI, `arm64_bvN`) with Samsung's own `A037FXXS8CYE1` firmware. It then compares the result, byte for byte, with the one running on a real A03s.

The phone moves to Android 14 without the maker's preinstalled apps. The system part shrinks from 3.7 GB to 2.6 GB.

### Read this first

- It **erases the phone**.
- The warranty, Samsung Pay and Secure Folder are gone **for good**, even if you go back to Samsung's system later.
- **There is no Google Play.** Apps that need Google services may not work.
- Do not count on calls or texts. They have not been tested.
- This LineageOS build does not update its security fixes by itself. Do not use the phone for banking or your main email.
- The installer has no button to go back to Samsung's system yet.
- Only do this on a phone you own. The installer unlocks it the official way. It does not bypass account locks and cannot open a locked phone.
- You do this at your own risk. The software is free and comes with no warranty.

### How to unlock the bootloader on the Galaxy A03s

The installer walks you through these steps with pictures and a timer. Unlocking erases the phone, so copy your photos and contacts first.

1. Sign out of every Google and Samsung account on the phone.
2. Go to **Settings → About phone → Software information** and tap **Build number** 7 times. In **Developer options**, turn on **OEM unlocking** and **USB debugging**.
3. Turn the phone off and unplug it.
4. Hold both volume keys and, while holding them, plug the cable into the PC. It can take 20 seconds until the teal **Warning** screen appears.
5. Hold volume up for about 10 seconds until you see **Unlock bootloader?**. A short press goes to Download mode instead, and you start again from step 3.
6. Press volume up once to agree. The phone erases itself and restarts.

### What keeps it safe

- It writes only the `cache`, `vbmeta` and `super` partitions. **It never writes the boot chain**, the part that can brick the phone for good.
- Every download is checked against a known hash. If the finished image differs by one byte from the proven one, it is not written.
- It checks that the phone is suitable **before** anything is erased.
- Right before writing, it asks the connected phone for its model. If the answer is wrong or missing, it does not write.
- If the power fails halfway, or the phone does not start afterwards, open the installer again and it shows how to write once more.

This page contains no Samsung, Google or LineageOS software. After you agree, your PC downloads it from Google, Samsung's own servers, [andyyan-gsi](https://sourceforge.net/projects/andyyan-gsi/) and [samloader-rs](https://github.com/topjohnwu/samloader-rs). That is about 7 GB, and it needs 21 GB of free disk space while it works.

## Tested so far

| What | Result |
|---|---|
| LineageOS on a real Galaxy A03s, using the same three files the installer builds | Boots and runs |
| Installer downloads, builds and compares everything from scratch | Pass |
| Installer detects, unlocks and writes a real phone from start to finish | Not tried |
| WiFi, speaker, camera, Bluetooth and calls on LineageOS | Not tried |
| How much faster the phone gets | Not measured |
| Going back to Samsung's system | Not tried |

Other people have installed a generic Android image (GSI) on the Galaxy A03s and [wrote down the results](https://github.com/phhusson/treble_experimentations/wiki/Samsung-Galaxy-A03s): WiFi, Bluetooth, speaker, camera, mobile data and voice calls work, NFC does not. The build here is a different one, so those items still count as not tried.

Did it work, or fail? [Tell us here](../../issues). The log in the installer (**Mở nhật ký**) already hides the serial number, the IMEI and your Windows user name.

## FAQ

### What should I try first on a slow phone?

Free up storage, then do a factory reset. Replace the system only if it is still slow, because you lose the warranty and some Samsung features.

### Does it come with Google Play?

No. Get apps from [F-Droid](https://f-droid.org), a store of free and open source apps.

### Do I need root?

No. You only unlock the bootloader, and the installer shows how.

### Can a failed install kill the phone?

The installer never touches the boot chain, so the phone can normally still enter Download mode and be written again. There is always some risk in replacing a system. Do not do it on a phone you cannot afford to lose.

## Build it yourself

It uses the compiler that comes with Windows. No Visual Studio needed.

```powershell
setup\build.ps1
```

To add a phone, edit [setup/src/Models.cs](setup/src/Models.cs). Only add a model you have installed yourself with success. A wrong image can break someone else's phone.

## License

© 2026 [nvtuehcmus](https://github.com/nvtuehcmus). [MIT](LICENSE) for the code here. Everything the installer downloads keeps its own license. Phonix Phone is not affiliated with Samsung, Google or LineageOS.
