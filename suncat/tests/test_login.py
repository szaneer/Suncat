"""@file
@brief Check the loopback login fixture's rejection paths without a real profile or network.
"""
from email.message import Message
from pathlib import Path
import ssl
import unittest
from unittest.mock import Mock, call, patch

import loopback_bridge as bridge
from lab import pair


class LoginTest(unittest.TestCase):
    """@brief Exercise credential and destination handling, including the two independent sign-in routes."""

    def setUp(self):
        """@brief Keep identity and transport synthetic. The integration test supplies the real ones."""
        self.fixture = object.__new__(bridge.Fixture)
        self.fixture.leaf = b'lab'
        self.fixture.context = object()

    def test_networked_container_rejected(self):
        """@brief No credentials may be read in a networked test environment."""
        with patch.object(Path, 'exists', return_value=True), \
                patch.object(Path, 'iterdir', return_value=[Path('/sys/class/net/lo'), Path('/sys/class/net/eth0')]), \
                patch.object(Path, 'read_text') as read:
            with self.assertRaises(RuntimeError):
                bridge.Fixture()
            read.assert_not_called()

    def test_destination_and_headers(self):
        """@brief Abort before connecting when the request can control routing or authentication."""
        with patch.object(bridge, 'HTTPSConnection') as connect:
            for url in ('http://127.0.0.1:48190/', 'https://127.0.0.1:48189/',
                        bridge.BASE + '@example.test/', 'https://localhost:48190/'):
                with self.assertRaises(ValueError):
                    self.fixture.request('GET', url, {})
            for header in ('Host', 'Authorization', 'proxy-Authorization', 'cookie'):
                with self.assertRaises(ValueError):
                    self.fixture.request('GET', bridge.BASE + '/', {header: 'blocked'})
            connect.assert_not_called()

    def test_wrong_leaf(self):
        """@brief The peer mismatch must prevent reading the secret or sending the request."""
        with patch.object(bridge, 'HTTPSConnection') as connect, patch.object(bridge, 'PASSWORD') as password:
            client = connect.return_value
            client.sock.getpeercert.return_value = b'other'
            with self.assertRaises(ssl.SSLError):
                self.fixture.request('GET', bridge.BASE + '/', {})
            client.request.assert_not_called()
            password.read_bytes.assert_not_called()
            client.close.assert_called_once()

    def test_challenges(self):
        """@brief Require an actual Basic challenge on both attempts, then HTML on success."""
        basic = Message()
        basic['WWW-Authenticate'] = 'Basic realm="test"'
        html = Message()
        html['Content-Type'] = 'text/html'
        challenge, ready = (401, basic, b''), (200, html, b'page')
        with patch.object(bridge, 'PASSWORD') as password, patch('builtins.print'):
            password.is_file.return_value = True
            self.fixture.request = Mock(side_effect=[challenge, challenge, ready] * 2)
            self.fixture.check_login()
            expected = []
            for url in (bridge.BASE + '/', bridge.BASE + '/pin'):
                expected.extend([call('GET', url, {}, login=False)] * 2 + [call('GET', url, {})])
            self.assertEqual(self.fixture.request.call_args_list, expected)
            for responses in ([ready], [challenge, (401, html, b'')], [challenge, challenge, challenge],
                              [challenge, challenge, (200, basic, b'page')]):
                self.fixture.request = Mock(side_effect=responses)
                with self.assertRaises(RuntimeError):
                    self.fixture.check_login()
            password.is_file.return_value = False
            with self.assertRaises(RuntimeError):
                self.fixture.check_login()

    def test_pairing_transport(self):
        """@brief Both requests use the pinned destination and an unexpected response stops the fixture."""
        fixture = Mock()
        fixture.request.side_effect = [(200, {}, b'{"pairings":[]}'), (200, {}, b'{"status":true}'), (403, {}, b'')]
        self.assertEqual(pair.pairing_api(fixture), {'pairings': []})
        self.assertTrue(pair.pairing_api(fixture, {'name': 'test'})['status'])
        with self.assertRaises(RuntimeError):
            pair.pairing_api(fixture)
        self.assertEqual([entry.args[:2] for entry in fixture.request.call_args_list],
                         [(method, bridge.BASE + '/api/pin') for method in ('GET', 'POST', 'GET')])

    def test_wait_for_one_stable_request(self):
        """@brief Stop on a stale or ambiguous request and never approve an invisible prompt."""
        client = Mock()
        client.poll.return_value = None
        one = {'pairings': [{'id': 'first'}]}
        empty = {'pairings': []}
        changed = {'pairings': [{'id': 'other'}]}
        multiple = {'pairings': one['pairings'] + changed['pairings']}
        with patch.object(pair, 'pairing_api') as api, patch.object(pair.time, 'sleep'), \
                patch.object(pair.subprocess, 'run') as visible:
            visible.return_value.returncode = 0
            api.side_effect = [empty, one, one]
            self.assertEqual(pair.wait_for_request(None, client), 'first')
            for sequence in ([multiple], [one, changed], [one, empty], [one, multiple]):
                api.side_effect = sequence
                with self.assertRaises(RuntimeError):
                    pair.wait_for_request(None, client)
            visible.return_value.returncode = 1
            for sequence in ([one, changed], [one, empty], [one] * 150):
                api.side_effect = sequence
                with self.assertRaises(RuntimeError):
                    pair.wait_for_request(None, client)
            client.poll.return_value = 1
            with self.assertRaises(RuntimeError):
                pair.wait_for_request(None, client)


if __name__ == '__main__':
    unittest.main()
