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
from zipfile import ZipFile

WAKE = Path(__file__).resolve().parents[1] / 'wake'
sys.path.insert(0, str(WAKE.parent))
sys.path.insert(0, str(WAKE))
import pack  # noqa: E402
import suncat_wake as wake  # noqa: E402
import suncat_route as route  # noqa: E402

MAC = '02:13:24:35:46:57'
HOME = {'ID': 'sender', 'UserID': 10, 'HostName': 'Home-Mac', 'DNSName': 'mac.example.ts.net.', 'Online': True,
        'TailscaleIPs': ['100.67.33.8', 'fd7a:115c:a1e0::3'],
        'PeerAPIURL': ['http://100.67.33.8:43210']}
GAME = {'ID': 'gaming', 'UserID': 10, 'HostName': 'GamingPC', 'DNSName': 'game.example.ts.net.', 'Online': True,
        'TailscaleIPs': ['100.67.33.9']}
SAMPLE = 'pong from GamingPC (100.67.33.9) via {} in {}'
SELF = {'ID': 'me', 'UserID': 10, 'TailscaleIPs': ['100.67.33.1']}
SERVER = (b'<root status_code="200"><hostname>test</hostname><appversion>1</appversion>'
          b'<uniqueid>fixture</uniqueid><ExternalPort>48189</ExternalPort><HttpsPort>48184</HttpsPort></root>')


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

    def test_connection_zip(self):
        """@brief Build twice and check that only portable, reviewed files were exported."""
        with tempfile.TemporaryDirectory() as td, redirect_stdout(StringIO()):
            path = Path(td, 'tools.zip')
            pack.connect_bundle(path)
            contents = path.read_bytes()
            pack.connect_bundle(path)
            self.assertEqual(contents, path.read_bytes())
            with ZipFile(path) as archive:
                self.assertEqual(set(archive.namelist()), {'Wake.command', 'suncat_wake.py', 'suncat_route.py',
                                                           'Readme.txt', 'LICENSE.txt', 'NOTICE.txt'})
                for name in ('Wake.command','suncat_wake.py','suncat_route.py'):
                    info = archive.getinfo(name)
                    self.assertEqual(info.external_attr >> 16, 0o100755)
                    self.assertEqual(archive.read(name), (WAKE/name).read_text().encode('utf-8'))

    def test_packet(self):
        """@brief Exactly one 102-byte magic packet goes to the LAN broadcast endpoint."""
        self.assertEqual(wake.normalize_mac('02-13-24-35-46-57'), MAC)
        self.assertEqual(wake.normalize_mac('021324354657'), MAC)
        for bad in ['ff:ff:ff:ff:ff:ff', '00'*6, '01:02:03:04:05:06', '', 'aa', 'ab;ls', MAC+'!',
                    '02:13-24:35:46:57', '02:1324:35:46:57']:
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
            for content in (b'{"SentTo":[0]}',b'{"SentTo":[""]}',b'{"SentTo":["ok"]}'+b' '*16384):
                reply.read.return_value = content
                with self.assertRaises(ValueError):
                    wake.send_remote(HOME, MAC)
            reply.read.return_value = SERVER
            self.assertTrue(wake.is_ready('127.0.0.1',48189))
            reply.read.return_value = b'not the host'
            self.assertFalse(wake.is_ready('127.0.0.1',48189))

    def test_check_before_wake(self):
        """@brief A responding PC receives no wake request and a sender cannot wake itself."""
        args = argparse.Namespace(mac=MAC,via='mac',check='game',port=48189,timeout=2)
        with patch.object(wake,'load_peers',return_value=[HOME,GAME]), patch.object(wake,'send_remote') as send, \
                patch.object(wake,'responds', return_value=False), \
                patch.object(wake,'is_ready',side_effect=[True,False,True,False]):
            self.assertIn('already',wake.run(args))
            send.assert_not_called()
            self.assertIn('responding',wake.run(args))
            send.assert_called_once_with(HOME,MAC)
            args.via='game'
            with self.assertRaises(ValueError):
                wake.run(args)

    def test_discovery_port_match(self):
        """@brief Do not confuse a dashboard, another host or stale port hints with Suncat."""
        self.assertTrue(wake.game_stream(SERVER,48189))
        self.assertFalse(wake.game_stream(SERVER,47989))
        self.assertTrue(wake.game_stream(SERVER.replace(b'4818',b'4798'),47989))
        for fixture in (SERVER+b'x', SERVER+b' '*32768, b'<!DOCTYPE root>'+SERVER, SERVER+b'\0',
                        SERVER.replace(b'48184',b'47984'), SERVER.replace(b'200',b'404'),
                        SERVER.replace(b'fixture',b''), SERVER.replace(b'</root>',b'<uniqueid>x</uniqueid></root>'),
                        b'<root status_code="200"><hostname>A</hostname><appversion>1</appversion></root>'):
            self.assertFalse(wake.game_stream(fixture,48189))

    def test_sender_owner(self):
        """@brief An explicitly selected home sender must still belong to the same personal account."""
        def status(peer, me=SELF):
            """@brief Return only test fixture data as a CLI would."""
            data = json.dumps({'BackendState':'Running', 'Self':me, 'Peer':{'p':peer}}).encode()
            return subprocess.CompletedProcess([],0,data,b'')
        with patch.object(wake,'tailscale',return_value='tailscale'), patch.object(wake.subprocess,'run') as run:
            run.return_value = status(HOME)
            self.assertEqual(wake.load_peers(owned=True), [HOME])
            for variation in ({'UserID':11}, {'Tags':['tag:pc']}, {'Expired':True}, {'ShareeNode':True},
                              {'ID':SELF['ID']}, {'TailscaleIPs':SELF['TailscaleIPs']}):
                run.return_value = status({**HOME, **variation})
                self.assertEqual(wake.load_peers(owned=True), [])
            for me in ({}, {**SELF,'Tags':['tag:mac']}, {**SELF,'UserID':0}, {**SELF,'TailscaleIPs':[]}):
                run.return_value = status(HOME,me)
                with self.assertRaises(ValueError):
                    wake.load_peers(owned=True)
            for changes in ({'HostName': [1]}, {'TailscaleIPs': ['bad',3]}, {'PeerAPIURL':'url'}):
                run.return_value = status({**HOME,**changes})
                with self.assertRaises(ValueError):
                    wake.load_peers()

    def test_awake_only(self):
        """@brief An online PC without a stream receives no wake packet. Never ask for its MAC."""
        args = argparse.Namespace(mac=None,via='mac',check='game',port=48189,timeout=2)
        with patch.object(wake,'load_peers',return_value=[HOME,GAME]), patch.object(wake,'send_remote') as send, \
                patch.object(wake,'responds',return_value=True), patch.object(wake,'wake_address') as prompt, \
                patch.object(wake,'is_ready',side_effect=[False,False,False,True]):
            with self.assertRaisesRegex(ValueError, "PC answers Tailscale"):
                wake.run(args)
            self.assertIn("already responding", wake.run(args))
            send.assert_not_called()
            prompt.assert_not_called()

    def test_status_only(self):
        """@brief Preview all three outcomes without changing the network or printing identifying details."""
        output = StringIO()
        with redirect_stdout(output), redirect_stderr(output), patch.object(wake,'load_peers',return_value=[GAME]), \
                patch.object(wake,'is_ready',side_effect=[True,False,False,False]), \
                patch.object(wake,'responds',side_effect=[True,False]), patch.object(wake,'wake_address') as prompt, \
                patch.object(wake,'send_local') as local, patch.object(wake,'send_remote') as remote:
            for expected in [0,1,1]:
                self.assertEqual(wake.main(['--status','GamingPC']), expected)
            for mock in (prompt,local,remote):
                mock.assert_not_called()
        for value in ("already responding","PC answers Tailscale","No reply from the PC"):
            self.assertIn(value,output.getvalue())
        for value in ("GamingPC","100.67",MAC):
            self.assertNotIn(value,output.getvalue())

    def test_ping_reply(self):
        """@brief Require a current Tailscale reply matching the gaming peer. A stale flag is insufficient."""
        with patch.object(wake,'tailscale',return_value='tailscale'), patch.object(wake.subprocess,'run') as run:
            valid = example('DERP(ord)','87ms')
            for data,expected in ((valid,True),("pong from 100.67.33.9 via DERP(sfo) in 50ms",True),
                                  (valid.replace("33.9","33.8"),False),("timed out",False),("",False)):
                run.return_value = subprocess.CompletedProcess([],0,data,'')
                self.assertEqual(wake.responds('100.67.33.9'),expected)
            self.assertEqual(run.call_args.args[0],['tailscale','ping','--until-direct=false','--c','1',
                                                     '--timeout=2s','100.67.33.9'])
            run.side_effect = subprocess.TimeoutExpired('ping',5)
            self.assertFalse(wake.responds('100.67.33.9'))
            with self.assertRaises(ValueError):
                wake.responds("192.0.2.1")

    def test_remote_change_and_warmup(self):
        """@brief A sender change is a stop. A PC that wakes with its host stopped gets a specific message."""
        args = argparse.Namespace(mac=MAC,via='mac',check='game',port=48189,timeout=1)
        with patch.object(wake,'load_peers') as peers, patch.object(wake,'send_remote') as send, \
                patch.object(wake,'responds',side_effect=[False,False,False,True]), \
                patch.object(wake,'is_ready',return_value=False), patch.object(wake.time,'monotonic',side_effect=[1,3]):
            for change in ({'ID':'changed'}, {'PeerAPIURL':['http://100.67.33.8:40404']}):
                peers.side_effect = [[HOME,GAME],[{**HOME,**change}]]
                with self.assertRaisesRegex(ValueError,"sender changed"):
                    wake.run(args)
            send.assert_not_called()
            peers.side_effect = [[HOME,GAME],[HOME,GAME]]
            with self.assertRaisesRegex(ValueError,"Wake was sent"):
                wake.run(args)
            send.assert_called_once_with(HOME,MAC)

    def test_private_prompt_and_status_guard(self):
        """@brief A MAC is optional only for interactive wake. Never interpret invalid status as a LAN send."""
        output = StringIO()
        with patch.object(wake.sys.stdin, 'isatty', return_value=True), \
                patch.object(wake.getpass,'getpass',return_value=MAC) as prompt, \
                patch.object(wake,'send_local') as send, redirect_stdout(output), redirect_stderr(output):
            self.assertEqual(wake.main(['--lan']),0)
            prompt.assert_called_once()
            send.assert_called_once_with(MAC)
            send.reset_mock()
            for options in (['--status',''], ['--status','game','--lan'], ['--via',' '], ['--check','','--lan'],
                            ['--status','game','--mac',MAC], ['--status','game','--port','48190']):
                with self.assertRaises(SystemExit):
                    wake.main(options)
            send.assert_not_called()
        self.assertNotIn(MAC,output.getvalue())
        with patch.object(wake.sys.stdin,'isatty',return_value=False), patch.object(wake,'send_local') as send:
            with self.assertRaises(ValueError):
                wake.wake_address(None)
            send.assert_not_called()

    @unittest.skipUnless(shutil.which('perl'), 'Mac helper requires Perl')
    def test_mac_helper(self):
        """@brief Check the Mac helper without calling Tailscale, curl or a real network."""
        source = r'''
        require $ARGV[0];
        die 'bad address' unless ethernet('02-13-24-35-46-57') eq '021324354657';
        my $peer = JSON::PP::decode_json($ARGV[1]);
        my @e = find_sender($peer, 'home-mac');
        die 'wrong endpoint' unless $e[0] eq '100.67.33.8' && $e[1] == 43210;
        eval { ethernet('ff:ff:ff:ff:ff:ff') }; die 'broadcast allowed' unless $@;
        eval { ethernet('02:13-24:35:46:57') }; die 'mixed allowed' unless $@;
        eval { find_sender($peer,'unknown') }; die 'unknown allowed' unless $@;
        eval { find_sender($peer,'home-mac','100.67.33.8') }; die 'self-wake allowed' unless $@;
        for my $key (qw(Expired ShareeNode Tags UserID ID Online)) {
            my $copy=JSON::PP::decode_json($ARGV[1]);
            $copy->{Peer}{p}{$key} = $key eq 'Tags' ? ['tag:x'] : $key eq 'ID' ? 'me' : $key eq 'Online' ? 0 : 1;
            eval { find_sender($copy,'home-mac') }; die 'unsafe sender accepted' unless $@;
        }
        $peer->{Peer}{p}{PeerAPIURL} = ['http://100.67.33.9:99'];
        eval { find_sender($peer,'home-mac') }; die 'mismatched peer' unless $@;
        for my $wrong (qw(100.063.33.9 100.127.1.256 100.64.0.001 100.128.0.10 127.0.0.1)) {
            die 'bad tail address' if tail_ip($wrong);
        }
        my $xml = $ARGV[2];
        die 'missing response' unless suncat_reply($xml);
        die 'too large' if suncat_reply($xml . (' ' x 32768));
        die 'doctype accepted' if suncat_reply('<!DOCTYPE root>'.$xml);
        $xml =~ s/48184/47984/g;
        die 'mismatched ports' if suncat_reply($xml);
        my @answers = (0, 0, 1);
        my @host = (1, 0, 0, 0);
        {
            no warnings 'redefine';
            local *main::ready = sub {shift @host};
            local *main::answers = sub {shift @answers};
            die 'healthy' unless check_pc('fixture');
            die 'offline' if check_pc('fixture');
            die 'offline' if check_pc('fixture');
            eval { check_pc('fixture') };
            die 'PC awake without app' unless $@ =~ /PC answers Tailscale/;
        }
        '''
        fixture = json.dumps({'BackendState':'Running','Self':SELF,'Peer':{'p': HOME}})
        subprocess.run(['perl','-e',source,str(WAKE/'Wake.command'),fixture,SERVER.decode()], check=True)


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
