/**
 * @file test-endpoint.cjs
 * @brief Run the same QML parser against manual LAN and Tailscale addresses. No requests are sent.
 */
const { readFileSync } = require("node:fs")
const { join } = require("node:path")
const { runInNewContext } = require("node:vm")
const test = require("node:test")
const assert = require("node:assert/strict")
const logic = {}
runInNewContext(readFileSync(join(__dirname, "client/gui/Endpoint.js"), "utf8"), logic)

test("private IPv4 with a visible stream port only", () => {
  for (const ip of ["100.64.0.1", "100.127.255.254", "10.0.1.8", "172.16.1.9", "172.31.9.21", "192.168.1.40"]) {
    const expected = ip + ":48189"
    assert.equal(logic.parse("  " + ip + "  ").target, expected)
    assert.equal(logic.parse(expected).target, expected)
    assert.equal(logic.parse(ip + ":47989").port, "47989")
    assert.equal(logic.parse(expected).route, ip.startsWith("100.") ? "Tailscale" : "Private network")
  }
  assert.equal(logic.parse("127.0.0.1:48189").route, "Local test")
  assert.equal(logic.parse("").error, "")
})

test("reject the dashboard, other ports, ambiguous numbers, public destinations and extra syntax", () => {
  for (const invalid of ["https://127.0.0.1:48190/", "http://10.1.1.1", "127.0.0.1", "169.254.1.2", "0.0.0.0",
      "1.1.1.1", "100.63.0.1", "100.128.0.1", "172.32.0.1", "192.169.1.1", "192.168.1.256", "10.000.0.1",
      "192.168.1.2:48190", "192.168.1.2:443", "10.0.0.1:048189", "10.0.0.1:", "10.2.3.4/24",
      "10.1.1.5#url", "10.1.1.2@host", "10.1.1.3;echo", "100.68.75.3:48189/secret", "10.1.1.1\u202e",
      "10.1.1.1\n10.1.1.2", "::1", "012.1.1.2", "0x0A.0.0.1"]) {
    assert.equal(logic.parse(invalid).target, undefined)
    assert.ok(logic.parse(invalid).error)
  }
})

test("partial input stays neutral without enabling a connection", () => {
  for (const value of ["1", "192.", "192.168.1.", "100.88.7", "10.1.2.3:", "10.1.2.3:4818", "10.1.2.3:479"]) {
    assert.equal(logic.incomplete(value), true)
    assert.equal(logic.parse(value).target, undefined)
  }
  for (const value of ["", "1.2.3.4", "192..", ".1", "192.0.0.256", "10.0.1.2:4:8",
      "http://10.1.2.3", "01", "192.168.1.2:48190", "10.1.2.3:25", "10.1.2.3:47989"]) {
    assert.equal(logic.incomplete(value), false)
  }
})

test("custom modes show exact geometry", () => {
  assert.equal(logic.resolution(3840, 2160), "4K")
  assert.equal(logic.resolution(1920, 1080), "1080p")
  assert.equal(logic.resolution(2560, 1600), "2560 × 1600")
})
