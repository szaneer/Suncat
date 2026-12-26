"""@file
@brief Check the loopback login fixture's rejection paths without a real profile or network.
"""
from email.message import Message
from pathlib import Path
import ssl
import unittest
from unittest.mock import Mock, call, patch

import loopback_bridge as bridge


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


if __name__ == '__main__':
    unittest.main()
