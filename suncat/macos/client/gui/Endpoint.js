/**
 * @file Endpoint.js
 * @brief Accept an explicit, canonical private host address. Never accept URLs, shell input or dashboard ports.
 */

/** @brief Return the route, port and validated target together. Nothing here makes a connection. */
function parse(raw) {
    var value = String(raw).trim()
    if (!value) return { error: "", target: "" }
    if (/^https?:/i.test(value) || /:48190$/.test(value))
        return {error: "That’s a dashboard address. Enter the PC address from Pair device."}
    var match = /^([0-9]{1,3})\.([0-9]{1,3})\.([0-9]{1,3})\.([0-9]{1,3})(?::([0-9]{1,5}))?$/.exec(value)
    var invalid = { error: "Use the PC’s private IPv4 address, with or without :48189." }
    if (!match) return invalid
    for (var i = 1; i <= 4; ++i)
        if (Number(match[i]) > 255 || String(Number(match[i])) !== match[i]) return invalid
    var a = Number(match[1]), b = Number(match[2])
    var tail = a === 100 && b >= 64 && b <= 127
    var local = a === 10 || (a === 172 && b >= 16 && b <= 31) || (a === 192 && b === 168)
    // Explicit local-only development fixture. Never assume loopback for a missing or invalid value.
    var loopback = value === "127.0.0.1:48189"
    if (!tail && !local && !loopback) return invalid
    var port = match[5] || "48189"
    if (port !== "48189" && port !== "47989")
        return {error: "Use :48189 for Suncat or :47989 for a standard Sunshine host."}
    return {target: match.slice(1, 5).join(".") + ":" + port,
            route: tail ? "Tailscale" : loopback ? "Local test" : "Private network",
            port: port, error: ""}
}

/** @brief Avoid warning while a person is typing a partial numeric address or known port. */
function incomplete(raw) {
    var value = String(raw).trim()
    var pieces = value.split(":")
    var octets = pieces[0].split(".")
    if (pieces.length > 2 || octets.length > 4 || !value) return false
    for (var i = 0; i < octets.length; i++) {
        if (octets[i] === "" && i === octets.length - 1 && i > 0 && pieces.length === 1) return true
        if (!/^(?:0|[1-9][0-9]{0,2})$/.test(octets[i]) || Number(octets[i]) > 255) return false
    }
    if (pieces.length === 1) return octets.length < 4
    if (octets.length !== 4 || pieces[1].length >= 5) return false
    return "48189".indexOf(pieces[1]) === 0 || "47989".indexOf(pieces[1]) === 0
}

/** @brief Use a short, familiar label for the current stream resolution without hiding custom modes. */
function resolution(w, h) {
    if (w === 3840 && h === 2160) return "4K"
    if (w * 9 === h * 16) return h + "p"
    return w + " × " + h
}
