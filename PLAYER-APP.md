# GH+ AC2 Player

Play Asheron's Call 2: Fallen Kings on a **GH+ AC2** world that someone hosts. This program only joins worlds: it cannot host
one and has no host controls.

## What you need

- Windows 10 or 11 with the **.NET 10 Desktop Runtime** (x64; Microsoft's download page for .NET 10, "Desktop Runtime").
- **Asheron's Call 2** (the 2002 release) installed: your own copy. The usual folder,
  `C:\Program Files (x86)\Microsoft Games\Asheron's Call 2`, is found by itself.
- The **world link** your host gave you. It starts with `wss://` and ends with `#` and a code. Keep it to yourself: it is the
  key to the world.

## Install

1. Right-click the zip and choose **Extract All…**; extract it somewhere you will find again.
2. Start **MOD-AC2S Player.exe** from the extracted folder (its window says GH+ AC2 Player). The program is not code-signed,
   so Windows may say *Windows protected your PC*: choose **More info** and **Run anyway** only if you trust where you got it.
3. Or run **Install.cmd** from the extracted folder: it checks for Windows 10 or 11 (x64) and the .NET 10 Desktop Runtime,
   installs the Player for your Windows account into `%LOCALAPPDATA%\Programs` (no administrator rights), and adds Start menu
   and desktop shortcuts and an entry in Settings > Apps that uninstalls it.

## First time: create your account

1. Paste the world link.
2. Choose an **account name** (3 to 32 letters, digits, dots, dashes or underscores).
3. Choose a **password**: at least 8 characters, letters and a digit, not your account name. Type it twice.
4. Choose a **PIN** of 4 to 8 digits (not one digit repeated, not a run like 1234). Type it twice. The PIN is only for this PC:
   it unlocks the sign-in the program keeps here, so you do not type your password every time.
5. Check the **Asheron's Call 2 folder** (**Choose…** if the game is somewhere else).
6. Press **Create account and sign in**. The world creates your account with that password at this first sign-in. If the
   account name is already yours on that world, this signs you in with your password instead.

## Every time after that

Type your PIN and press **Play** (or Enter). The program signs in to the world and starts the game. If the game shows its
Configuration window first, press OK; it can take about 30 seconds to connect. Keep the player window open while you play (it
minimises itself); closing it disconnects the game.

- **Change PIN**: choose a new one (you need the current one).
- **Game folder…**: if the game is installed somewhere unusual.
- **Sign out of this PC**: forgets the saved sign-in here. Your account and characters stay on the world.

## Updates

The GH+ AC2 Player does not update itself: new versions are in the repository's releases. Extract the new one over the old
folder (your sign-in is kept elsewhere, for your Windows account).

## Safety

- The connection to the world is **encrypted** (TLS): the program joins only `wss://` worlds (or one on this PC).
- Your **password never leaves this PC**. The world keeps a check value made from it, and at every sign-in the program proves it
  knows the password without sending it.
- On this PC the password and the world link are kept **sealed twice**: with your PIN (AES-256-GCM, the key made from the PIN
  with 300,000 rounds of PBKDF2-SHA256) and with Windows' own protection for your Windows account.
- Five wrong PINs in a row lock the program for five minutes; ten forget the saved password (set it up again with your
  password: your account is kept).
- Forgot your password? Your host can reset it (Host controls: **Password reset**). Then press **Sign out of this PC** and
  **Create account and sign in** with the same account name and a new password.
