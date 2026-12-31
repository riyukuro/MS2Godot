using System.Net;
using System.Net.Sockets;
using Maple2.PacketLib.Tools;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The extended dialect's take-every-reward trophy send: its bytes and its limits, and that no stock connection ever has it, not even held.</summary>
public class TrophyClaimAllTests {
    static byte[] Bytes(IProfileOutPacket p, ProtocolProfile profile) { var w = new ByteWriter(); p.Write(w, profile); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test] public void ItIsCommand100ThenTheCountThenEachId() {
        Assert.That(Bytes(new TrophyClaimAll([7, 0x01020304]), ProtocolProfile.Gms2Extended),
            Is.EqualTo(new byte[] { 100, 2, 0, 0, 0, 7, 0, 0, 0, 4, 3, 2, 1 }));
        Assert.That(new TrophyClaimAll([1]).Op, Is.EqualTo(Outbound.Achieve));
    }

    [Test] public void OnlyTheExtendedProfileSendsIt() {
        var p = new TrophyClaimAll([1, 2, 3]);
        Assert.That(p.SentOn(ProtocolProfile.Gms2Extended), Is.True);
        Assert.That(p.SentOn(ProtocolProfile.Gms2), Is.False);
        Assert.That(p.SentOn(ProtocolProfile.Kms2525), Is.False);
        Assert.That(p.SentOn(ProtocolProfile.Default), Is.False);
    }

    [Test] public void NoIdsAndTooManyIdsAreNeverSent() {
        Assert.That(new TrophyClaimAll([]).SentOn(ProtocolProfile.Gms2Extended), Is.False);
        Assert.That(new TrophyClaimAll(new int[TrophyClaimAll.Most]).SentOn(ProtocolProfile.Gms2Extended), Is.True);
        Assert.That(new TrophyClaimAll(new int[TrophyClaimAll.Most + 1]).SentOn(ProtocolProfile.Gms2Extended), Is.False);
    }

    /// <summary>A send the profile has none of is not held while the socket is down either, so a later reconnect cannot put it on another server's wire.</summary>
    [Test] public async Task AStockConnectionNeverHoldsIt() {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint) listener.LocalEndpoint).Port;
        var accept = listener.AcceptTcpClientAsync();
        using var t = new TcpTransport();
        await t.ConnectAsync("127.0.0.1", port);
        (await accept).Close();   // the server drops the connection: no reconnect is allowed, so sends are held
        for (int i = 0; i < 400 && !t.IsClosed; i++) await Task.Delay(10);
        Assert.That(t.IsClosed, Is.True);
        await t.SendAsync(new TrophyClaimAll([1, 2]));
        Assert.That(t.Channel.Out.TakePending(), Is.Empty, "held on a stock profile");
        await t.SendAsync(new CinematicSkipTrigger());
        Assert.That(t.Channel.Out.TakePending(), Has.Length.EqualTo(1), "a send the profile has is held, as before");
        listener.Stop();
    }
}
