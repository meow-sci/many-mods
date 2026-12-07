using System.Text;
using NUnit.Framework;
using purrTTY.Kfs.Catalog;
using purrTTY.Kfs.Runtime;
using purrTTY.Kfs.Testing;
using purrTTY.Pty;

namespace purrTTY.Kfs.Tests.Runtime;

/// <summary>
/// Phase 0 of the in-game PTY plan: the ABI the <c>x_pty_*</c> services rest on, proven with the
/// game's own kC compiler and VM. A <c>const void *</c> / <c>void *</c> parameter compiles to one
/// <c>ptr</c> cell; a string literal and a local array pass RAM addresses the host can read
/// (<c>ReadRam</c>) and fill (<c>WriteRam</c>); an address outside RAM is refused with
/// <c>-X_EFAULT</c>, never a trap.
/// </summary>
[TestFixture]
public sealed class PtyAbiTests : RuntimeFixture
{
    [SetUp]
    public void FreshRegistry()
    {
        PtyRegistry.Shared.Clear();
        KfsTty.Clear();
    }

    [TearDown]
    public void ClearRegistry()
    {
        PtyServices.CloseAll();
        PtyRegistry.Shared.Clear();
        KfsTty.Clear();
    }

    [Test]
    public void Pointer_parameters_are_one_ptr_cell_in_the_table()
    {
        var write = Runtime.Tables.Services[Svc.PtyWrite];
        var read = Runtime.Tables.Services[Svc.PtyRead];
        Assert.That(write.ArgTypes, Is.EqualTo(new[] { "u32", "ptr", "u32" }));
        Assert.That((write.ArgCells, write.ResultCells), Is.EqualTo((3, 1)));
        Assert.That(read.ArgTypes, Is.EqualTo(new[] { "u32", "ptr", "u32" }));
        Assert.That(XCatalog.Catalog.ById(Svc.PtyWrite)!.Prototype, Is.EqualTo("int32_t x_pty_write(uint32_t fd, const void *buf, uint32_t len)"));
    }

    [Test]
    public void A_string_literal_reaches_the_pty_through_ReadRam()
    {
        GamePty pty = PtyRegistry.Shared.Create(1);
        using SimVehicle v = Vehicle(name: "abi-literal");
        KfsTty.BindComputer(v.Computer, 1);
        v.LoadKc(Kc.Ticked("""
            if (k == 0u) { int32_t r = x_pty_write(1u, "hi\x1b[31m!", 8u); kfs_logf("w %d", r); }
            """));
        v.Run(0.3);

        Assert.That(v.LogText, Does.Contain("w 8"), v.Dump());
        Assert.That(Drain(pty), Is.EqualTo("hi\u001b[31m!"));
        Assert.That(pty.OpenCount, Is.EqualTo(1), "the standard descriptors hold one carrier reference");
    }

    [Test]
    public void A_local_buffer_is_filled_through_WriteRam()
    {
        GamePty pty = PtyRegistry.Shared.Create(1);
        using SimVehicle v = Vehicle(name: "abi-read");
        KfsTty.BindComputer(v.Computer, 1);
        v.LoadKc(Kc.Ticked("""
            uint8_t buf[8];
            if (k == 0u) { x_pty_write(1u, "", 0u); }
            if (k == 2u) {
                buf[0] = 0u; buf[1] = 0u; buf[2] = 0u;
                int32_t r = x_pty_read(0u, buf, 8u);
                kfs_logf("r %d %u %u %u", r, (uint32_t)buf[0], (uint32_t)buf[1], (uint32_t)buf[2]);
            }
            """));
        v.Run(0.15);   // tick 0 opened the standard descriptors: the carrier is up
        Assert.That(pty.HasCarrier, Is.True, v.Dump());
        Assert.That(pty.MasterInput("AZ\r"u8, 0), Is.EqualTo(3));
        v.Run(0.3);

        Assert.That(v.LogText, Does.Contain("r 3 65 90 13"), v.Dump());
        Assert.That(pty.InputAvailable, Is.EqualTo(0));
    }

    [Test]
    public void A_null_or_out_of_range_buffer_is_EFAULT_not_a_trap()
    {
        PtyRegistry.Shared.Create(1);
        using SimVehicle v = Vehicle(name: "abi-fault");
        KfsTty.BindComputer(v.Computer, 1);
        v.LoadKc(Kc.Ticked("""
            if (k == 0u) {
                int32_t a = x_pty_write(1u, (const void *)0, 4u);
                int32_t b = x_pty_read(0u, (void *)0, 4u);
                kfs_logf("f %d %d", a, b);
            }
            """));
        v.Run(0.3);

        Assert.That(v.LogText, Does.Contain($"f {-(int)PtyErrno.Fault} {-(int)PtyErrno.Fault}"), v.Dump());
        Assert.That(v.Trap, Is.Null);
    }

    [Test]
    public void No_controlling_pty_is_ENOTTY()
    {
        using SimVehicle v = Vehicle(name: "abi-notty");
        v.LoadKc(Kc.Ticked("""
            if (k == 0u) { kfs_logf("n %d %u", x_pty_write(1u, "x", 1u), x_pty_poll(1u)); }
            """));
        v.Run(0.3);

        Assert.That(v.LogText, Does.Contain($"n {-(int)PtyErrno.Notty} 0"), v.Dump());
    }

    private static string Drain(GamePty pty)
    {
        var buffer = new byte[4096];
        int n = pty.DrainOutput(buffer);
        return Encoding.UTF8.GetString(buffer, 0, n);
    }
}
