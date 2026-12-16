using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using ZeroCue.DataProbe.Services;
using Xunit;

namespace ZeroCue.Tests.Input;

/// <summary>Only builds events; nothing here sends a key to the desktop.</summary>
public class KeyEventComposerTests
{
    private const uint Extended = KeyEventComposer.ExtendedKeyFlag;
    private const uint KeyUp = KeyEventComposer.KeyUpFlag;

    // What MAPVK_VK_TO_VSC_EX returns on Windows 11, including the missing E0 of the navigation keys.
    private static readonly Dictionary<ushort, uint> WindowsMap = new()
    {
        [0x0D] = 0x1C, [0x13] = 0xE11D, [0x2C] = 0x54, [0x4E] = 0x31,
        [0x21] = 0x49, [0x22] = 0x51, [0x23] = 0x4F, [0x24] = 0x47,
        [0x25] = 0x4B, [0x26] = 0x48, [0x27] = 0x4D, [0x28] = 0x50,
        [0x2D] = 0x52, [0x2E] = 0x53, [0x5B] = 0xE05B, [0x5C] = 0xE05C,
        [0x67] = 0x47, [0x6F] = 0xE035, [0x7C] = 0x64, [0x90] = 0x45,
        [0xA0] = 0x2A, [0xA1] = 0x36, [0xA2] = 0x1D, [0xA3] = 0xE01D, [0xA4] = 0x38, [0xA5] = 0xE038,
        [0xAD] = 0xE020, [0xAE] = 0xE02E, [0xAF] = 0xE030,
        [0xB0] = 0xE019, [0xB1] = 0xE010, [0xB2] = 0xE024, [0xB3] = 0xE022,
        [0xBF] = 0x2B,
    };

    private static uint Map(ushort virtualKey) => WindowsMap.GetValueOrDefault(virtualKey);

    [Theory]
    [InlineData(0x4E, 0x31, false)] // N
    [InlineData(0x0D, 0x1C, false)] // Enter
    [InlineData(0x67, 0x47, false)] // Numpad 7: same scan code as Home, not extended
    [InlineData(0x7C, 0x64, false)] // F13
    [InlineData(0xBF, 0x2B, false)] // OEM key, Spanish position
    [InlineData(0xA0, 0x2A, false)] // LShift
    [InlineData(0xA1, 0x36, false)] // RShift
    [InlineData(0xA2, 0x1D, false)] // LCtrl
    [InlineData(0xA4, 0x38, false)] // LAlt
    [InlineData(0xA3, 0x1D, true)] // RCtrl
    [InlineData(0xA5, 0x38, true)] // RAlt
    [InlineData(0x21, 0x49, true)] // PageUp
    [InlineData(0x22, 0x51, true)] // PageDown
    [InlineData(0x23, 0x4F, true)] // End
    [InlineData(0x24, 0x47, true)] // Home
    [InlineData(0x25, 0x4B, true)] // Left
    [InlineData(0x26, 0x48, true)] // Up
    [InlineData(0x27, 0x4D, true)] // Right
    [InlineData(0x28, 0x50, true)] // Down
    [InlineData(0x2C, 0x37, true)] // PrintScreen
    [InlineData(0x2D, 0x52, true)] // Insert
    [InlineData(0x2E, 0x53, true)] // Delete
    [InlineData(0x5B, 0x5B, true)] // LWin
    [InlineData(0x5C, 0x5C, true)] // RWin
    [InlineData(0x6F, 0x35, true)] // Numpad divide
    [InlineData(0x90, 0x45, true)] // NumLock
    [InlineData(0xAD, 0x20, true)] // Volume mute
    [InlineData(0xAE, 0x2E, true)] // Volume down
    [InlineData(0xAF, 0x30, true)] // Volume up
    [InlineData(0xB0, 0x19, true)] // Next track
    [InlineData(0xB1, 0x10, true)] // Previous track
    [InlineData(0xB2, 0x24, true)] // Stop
    [InlineData(0xB3, 0x22, true)] // Play/pause
    public void CarriesVirtualKeyScanCodeAndExtendedFlag(int virtualKey, int scanCode, bool extended)
    {
        var composer = new KeyEventComposer(Map);
        var flags = extended ? Extended : 0;

        Assert.Equal(new KeyEvent((ushort)virtualKey, (ushort)scanCode, flags), composer.Down((ushort)virtualKey));
        Assert.Equal(new KeyEvent((ushort)virtualKey, (ushort)scanCode, flags | KeyUp), composer.Up((ushort)virtualKey));
    }

    [Theory]
    [InlineData(0xE8, 0u)] // Not in the layout
    [InlineData(0x13, 0u)] // Pause: E1 sequence
    [InlineData(0xB4, Extended)] // Launch mail, missing from this map
    public void KeysWithoutAUsableScanCodeFallBackToTheVirtualKey(int virtualKey, uint flags)
    {
        Assert.Equal(new KeyEvent((ushort)virtualKey, 0, flags), new KeyEventComposer(Map).Down((ushort)virtualKey));
    }

    [Fact]
    public void ReleaseRepeatsThePressedScanCodeAfterALayoutChange()
    {
        uint scanCode = 0x1E; // A on QWERTY
        var composer = new KeyEventComposer(_ => scanCode);
        composer.Down(0x41);

        scanCode = 0x10; // A on AZERTY
        Assert.Equal(0x1E, composer.Down(0x41).ScanCode);
        Assert.Equal(new KeyEvent(0x41, 0x1E, KeyUp), composer.Up(0x41));

        // The next press uses the new layout.
        Assert.Equal(0x10, composer.Down(0x41).ScanCode);
    }

    [Fact]
    public void ReleaseWithoutAPressStillReleasesTheKey()
    {
        Assert.Equal(new KeyEvent(0x24, 0x47, Extended | KeyUp), new KeyEventComposer(Map).Up(0x24));
    }

    [Fact]
    public void WindowsMappingOmitsTheExtendedPrefixOfNavigationKeys()
    {
        // Documents why the composer keeps its own extended list. Read-only call.
        Assert.Equal(0x47u, MapVirtualKey(0x24, 4));
        Assert.Equal(0xE01Du, MapVirtualKey(0xA3, 4));
    }

    [Fact]
    public void FailureLimiterReportsOncePerIntervalWithTheSkippedCount()
    {
        var limiter = new SendInputFailureLimiter(TimeSpan.FromSeconds(30));

        Assert.True(limiter.ShouldReport(TimeSpan.Zero, out var failures));
        Assert.Equal(1, failures);
        Assert.False(limiter.ShouldReport(TimeSpan.FromSeconds(1), out _));
        Assert.False(limiter.ShouldReport(TimeSpan.FromSeconds(29), out _));
        Assert.True(limiter.ShouldReport(TimeSpan.FromSeconds(30), out failures));
        Assert.Equal(3, failures);
    }

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static extern uint MapVirtualKey(uint code, uint mapType);
}
