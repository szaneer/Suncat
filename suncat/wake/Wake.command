#!/usr/bin/perl
# @file Wake.command
# @brief Send a single Wake-on-LAN request, directly or from your own Tailscale peer.
use strict;
use warnings;
use Socket qw(AF_INET SOCK_DGRAM SOL_SOCKET SO_BROADCAST inet_aton sockaddr_in);
use JSON::PP qw(decode_json);
use IO::Socket::INET;

$| = 1;

## @brief Prompt at the terminal without recording the reply on disk.
sub ask {
    print shift;
    my $text = <STDIN>;
    die "Cancelled.\n" unless defined $text;
    $text =~ s/^\s+|\s+$//g;
    return $text;
}

## @brief Validate a physical Ethernet address before constructing the wake request.
sub ethernet {
    my ($text) = @_;
    die "Enter the Ethernet MAC, for example 02:13:24:35:46:57.\n"
        unless $text =~ /^(?:[a-f0-9]{2}[:-]?){5}[a-f0-9]{2}$/i;
    $text =~ s/[:-]//g;
    die "Use a unicast Ethernet address.\n" if hex(substr($text, 0, 2)) & 1 or $text eq '000000000000';
    return lc $text;
}

## @brief Resolve the peer port only from the local Tailscale CLI's own status.
sub find_sender {
    my ($status, $name) = @_;
    die "Connect Tailscale on this Mac first.\n" unless ($status->{BackendState} // '') eq 'Running';
    my @peers = grep {
        my $dns = lc($_->{DNSName} // '');
        $dns =~ s/\.$//;
        my ($short) = split /\./, $dns;
        grep {defined $_ && lc($_) eq lc($name)} ($dns, $short, $_->{HostName}, @{$_->{TailscaleIPs} // []})
    } values %{$status->{Peer} // {}};
    die "Use the Tailscale IPv4 of one separate, always-on home computer.\n" unless @peers == 1;
    my $peer = $peers[0];
    die "That computer appears offline. Choose an awake device on your home LAN.\n" unless $peer->{Online};
    my %ips = map {$_ => 1} @{$peer->{TailscaleIPs} // []};
    for my $url (@{$peer->{PeerAPIURL} // []}) {
        next unless $url =~ m{^http://(100\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})):(\d{1,5})/?$};
        return ($1, $5) if $ips{$1} and $2 >= 64 and $2 < 128 and $3 < 256 and $4 < 256 and $5 > 0 and $5 <= 65535;
    }
    die "No Tailscale peer API found. Update Tailscale or wake from the home LAN.\n";
}

## @brief Send one limited broadcast on the Mac's active local network.
sub local_wake {
    my ($mac) = @_;
    my $packet = ("\xff" x 6) . (pack('H*', $mac) x 16);
    socket(my $socket, AF_INET, SOCK_DGRAM, 0) or die "Cannot open a UDP socket: $!\n";
    setsockopt($socket, SOL_SOCKET, SO_BROADCAST, 1) or die "Cannot enable LAN broadcast: $!\n";
    send($socket, $packet, 0, sockaddr_in(9, inet_aton("255.255.255.255"))) == 102
        or die "Could not send. Check Local Network access for Terminal.\n";
}

## @brief Use Tailscale's own permission-checked peer endpoint over the encrypted tunnel.
sub remote_wake {
    my ($mac, $name) = @_;
    my ($cli) = grep { -x $_ } ('/Applications/Tailscale.app/Contents/MacOS/Tailscale',
        '/opt/homebrew/bin/tailscale', '/usr/local/bin/tailscale');
    die "Open Tailscale and install its command line tool first.\n" unless $cli;
    local $SIG{ALRM} = sub { die "The apartment computer did not answer in time.\n" };
    alarm 15;
    open(my $out, '-|', $cli, 'status', '--json') or die "Could not start Tailscale.\n";
    local $/;
    my $raw = <$out>;
    close($out) or die "Could not read Tailscale status. Connect this Mac first.\n";
    my ($ip, $port) = find_sender(decode_json($raw), $name);
    my $address = join(':', $mac =~ /(..)/g);
    open(my $reply, '-|', '/usr/bin/curl', '-q', '--silent', '--show-error', '--max-time', '8',
         '--noproxy', '*', '--write-out', "\n%{http_code}", '--data-urlencode', "mac=$address",
         "http://$ip:$port/v0/wol") or die "Cannot start curl.\n";
    my $body = <$reply>;
    close($reply) or die "Tailscale peer request failed.\n";
    alarm 0;
    $body =~ s/\n(\d{3})$// or die "No response.\n";
    my $code = $1;
    die "Permission denied. Use your own untagged computer on the same Tailscale account.\n" if $code == 403;
    die "Wake service unavailable (HTTP $code). Check Tailscale on the home computer.\n" unless $code == 200;
    my $sent = decode_json($body)->{SentTo};
    die "No network interface sent the packet.\n" unless ref($sent) eq 'ARRAY' and @$sent;
}

## @brief Collect the two local inputs. Never store them or install a listener.
sub main {
    print "\n  SUNCAT  /  Wake gaming PC\n\n";
    my $mac = ethernet(ask("Gaming PC Ethernet MAC: "));
    my $sender = ask("Press Return for home Wi-Fi, or enter the OTHER home computer's Tailscale name: ");
    if (length($sender)) { remote_wake($mac, $sender) } else { local_wake($mac) }
    print "Wake sent. Wait 30 seconds, then refresh Moonlight to confirm.\n";
}
main() unless caller;
1;
