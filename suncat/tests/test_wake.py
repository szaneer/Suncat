"""@file
@brief Confirm local wake packets, strict Tailscale peer targeting and anonymous route reports.
"""
import argparse
from contextlib import redirect_stderr, redirect_stdout
from io import StringIO
import json
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

WAKE = Path(__file__).resolve().parents[1] / 'wake'
sys.path.insert(0, str(WAKE))
import suncat_wake as wake  # noqa: E402
import suncat_route as route  # noqa: E402

MAC = '02:13:24:35:46:57'
HOME = {'HostName': 'Home-Mac', 'DNSName': 'mac.example.ts.net.', 'Online': True,
        'TailscaleIPs': ['100.67.33.8', 'fd7a:115c:a1e0::3'],
        'PeerAPIURL': ['http://100.67.33.8:43210']}
GAME = {'HostName': 'GamingPC', 'DNSName': 'game.example.ts.net.', 'Online': True,
        'TailscaleIPs': ['100.67.33.9']}
SAMPLE = 'pong from GamingPC (100.67.33.9) via {} in {}'


def example(path, latency):
    """@brief Reproduce only the public CLI syntax using documentation-only endpoint addresses."""
    return SAMPLE.format(path, latency)


def trace():
    """@brief Include negotiation, relay changes, a timeout and a sustained direct connection."""
    return '\n'.join([
        example('DERP(sfo)', '110ms'), example('DERP(sfo)', '110ms'), example('192.0.2.1:1234', '90ms'),
        example('192.0.2.1:1234', '51ms'), example('[2001:db8::1]:4567', '50ms'),
        example('peer-relay(x)', '52ms'), 'ping "100.67.33.9" timed out', example('DERP(ord)', '71ms'),
    ])


class WakeTests(unittest.TestCase):
    """@brief Block all network access except the explicitly mocked device endpoints."""

    def test_packet(self):
        """@brief Exactly one 102-byte magic packet goes to the LAN broadcast endpoint."""
        self.assertEqual(wake.normalize_mac('02-13-24-35-46-57'), MAC)
        self.assertEqual(wake.normalize_mac('021324354657'), MAC)
        for bad in ['ff:ff:ff:ff:ff:ff', '00'*6, '01:02:03:04:05:06', '','','aa', 'ab;ls', MAC+'!']:
            with self.assertRaises(ValueError):
                wake.normalize_mac(bad)
        with patch.object(wake.socket, 'socket') as sock:
            wake.send_local(MAC)
            connection = sock.return_value.__enter__.return_value
            expected = b'\xff' * 6 + bytes.fromhex('021324354657') * 16
            connection.sendto.assert_called_once_with(expected, ('255.255.255.255', 9))

    def test_status_and_unique_peer(self):
        """@brief Require an unambiguous peer from local status and an online wake sender."""
        encoded = json.dumps({'BackendState':'Running', 'Peer':{'p': HOME, 't': GAME}}).encode()
        with patch.object(wake, 'tailscale', return_value='tailscale'), patch.object(wake.subprocess, 'run') as call:
            call.return_value = subprocess.CompletedProcess([],0,encoded,b'')
            peers = wake.load_peers()
            self.assertEqual(peers, [HOME,GAME])
            call.return_value = subprocess.CompletedProcess([],0,b'{"BackendState":"Stopped"}',b'')
            with self.assertRaises(ValueError):
                wake.load_peers()
        for name in ('mac', 'Home-Mac', 'mac.example.ts.net', '100.67.33.8', 'MAC.EXAMPLE.TS.NET.'):
            self.assertEqual(wake.find_peer(peers, name), HOME)
        with self.assertRaises(ValueError):
            wake.find_peer(peers+[HOME], 'mac')
        with self.assertRaises(ValueError):
            wake.find_peer(peers, 'other')
        with self.assertRaises(ValueError):
            wake.peer_address({**HOME,'Online':False})

    def test_only_advertised_tailnet_api(self):
        """@brief Reject off-tailnet, other-peer, path-changing and credential-bearing endpoints."""
        self.assertEqual(wake.peer_address(HOME), ('100.67.33.8',43210))
        ipv6 = {**HOME,'PeerAPIURL':['http://[fd7a:115c:a1e0::3]:54000']}
        self.assertEqual(wake.peer_address(ipv6), ('fd7a:115c:a1e0::3',54000))
        for url in ('http://192.168.1.1:8080','http://100.67.33.9:80','http://example.invalid:80',
                    'https://100.67.33.8:99','http://100.67.33.8:9/custom',
                    'http://100.67.33.8:1?query','http://100.67.33.8:1#x',
                    'http://x@100.67.33.8:1', 'http://100.67.33.8:99999', 'http://127.0.0.1:9'):
            with self.subTest(url=url), self.assertRaises(ValueError):
                wake.peer_address({**HOME,'PeerAPIURL':[url]})

    def test_peer_request_and_refusals(self):
        """@brief Send only the MAC as form data. Check denials, redirects and empty send results."""
        with patch.object(wake.http.client, 'HTTPConnection') as http:
            conn = http.return_value
            reply = conn.getresponse.return_value
            reply.status = 200
            reply.read.return_value = b'{"SentTo":["ethernet"],"Errors":[]}'
            wake.send_remote(HOME, MAC)
            http.assert_called_once_with('100.67.33.8', 43210, timeout=8)
            conn.request.assert_called_once_with('POST','/v0/wol','mac=02%3A13%3A24%3A35%3A46%3A57',
                                                 {'Content-Type':'application/x-www-form-urlencoded'})
            conn.close.assert_called_once()
            reply.read.return_value = b'{"SentTo":[]}'
            for status in (200, 302, 403, 404, 500):
                reply.status = status
                with self.assertRaises(ValueError):
                    wake.send_remote(HOME, MAC)
            reply.status = 200
            reply.read.return_value = b'<root><hostname>test</hostname><appversion>1</appversion></root>'
            self.assertTrue(wake.is_ready('127.0.0.1',48189))
            reply.read.return_value = b'not the host'
            self.assertFalse(wake.is_ready('127.0.0.1',48189))

    def test_check_before_wake(self):
        """@brief A responding PC receives no wake request and a sender cannot wake itself."""
        args = argparse.Namespace(mac=MAC,via='mac',check='game',port=48189,timeout=2)
        with patch.object(wake,'load_peers',return_value=[HOME,GAME]), patch.object(wake,'send_remote') as send, \
                patch.object(wake,'is_ready',side_effect=[True,False,True,False]):
            self.assertIn('already',wake.run(args))
            send.assert_not_called()
            self.assertIn('responding',wake.run(args))
            send.assert_called_once_with(HOME,MAC)
            args.via='game'
            with self.assertRaises(ValueError):
                wake.run(args)

    @unittest.skipUnless(shutil.which('perl'), 'Mac helper requires Perl')
    def test_mac_helper(self):
        """@brief Check the two pure Perl functions. Do not broadcast anything."""
        source = r'''
        require $ARGV[0];
        die 'bad address' unless ethernet('02-13-24-35-46-57') eq '021324354657';
        my $peer = JSON::PP::decode_json($ARGV[1]);
        my @e = find_sender($peer, 'home-mac');
        die 'wrong endpoint' unless $e[0] eq '100.67.33.8' && $e[1] == 43210;
        eval { ethernet('ff:ff:ff:ff:ff:ff') }; die 'broadcast allowed' unless $@;
        eval { find_sender($peer,'unknown') }; die 'unknown allowed' unless $@;
        $peer->{Peer}{p}{PeerAPIURL} = ['http://100.67.33.9:99'];
        eval { find_sender($peer,'home-mac') }; die 'mismatched peer' unless $@;
        '''
        fixture = json.dumps({'BackendState':'Running','Peer':{'p': HOME}})
        subprocess.run(['perl','-e',source,str(WAKE/'Wake.command'),fixture], check=True)


class RouteTests(unittest.TestCase):
    """@brief Verify path classification without printing real device names or IP addresses."""

    def test_direct_and_indirect(self):
        """@brief Parse current CLI syntax, fractions, sub-millisecond and unknown endpoints safely."""
        report = route.summary(route.parse(trace()), 5)
        self.assertIn('Route: mixed',report)
        self.assertIn('Direct: 2',report)
        self.assertIn('Replies: 4',report)
        self.assertIn('Median RTT: 51.50 ms',report)
        self.assertIn('P95 RTT: 71.00 ms',report)
        for secret in ('GamingPC','100.67','192.0.2','2001:db8','sfo','ord'):
            self.assertNotIn(secret,report)
        self.assertTrue(route.endpoint('[2001:db8::1]:42666'))
        self.assertFalse(route.endpoint('unknown:443'))
        self.assertFalse(route.endpoint('192.0.2.1:90000'))
        self.assertEqual(route.parse(example('disco','1.012s')), [route.Result('unknown',1012.)])
        self.assertEqual(route.parse(example('192.0.2.1:9','450µs')), [route.Result('direct',.45)])
        with self.assertRaises(ValueError):
            route.summary(route.parse(trace()),20)
        with self.assertRaises(ValueError):
            route.summary([None]*8,5)

    def test_bounded_ping_and_private_report(self):
        """@brief Resolve a peer to its verified Tailscale IP and create a private, redacted file."""
        result = subprocess.CompletedProcess([],0,trace(),'')
        with patch.object(route,'load_peers',return_value=[GAME]), patch.object(route,'tailscale',return_value='tailscale'), \
                patch.object(route.subprocess,'run',return_value=result) as ping:
            report = route.measure('game',5)
            self.assertEqual(ping.call_args.args[0],
                             ['tailscale','ping','--until-direct=false','--c','8','--timeout=2s','100.67.33.9'])
            for name, n in (('--help',20),('unknown',20),('game',99),('game',0)):
                with self.assertRaises(ValueError):
                    route.measure(name,n)
            ping.assert_called_once()
        with tempfile.TemporaryDirectory() as td, patch.object(Path,'home',return_value=Path(td)):
            path = Path(td,'Suncat',route.save(report))
            self.assertEqual(path.read_text(),report)
            if sys.platform != 'win32':
                self.assertEqual(stat.S_IMODE(path.stat().st_mode),0o600)
        output = StringIO()
        with redirect_stdout(output), redirect_stderr(output), patch.object(route,'measure',side_effect=subprocess.TimeoutExpired(['tailscale','private-name'],3)):
            self.assertEqual(route.main(['game']),1)
        self.assertNotIn('private-name',output.getvalue())


if __name__ == '__main__':
    unittest.main()
