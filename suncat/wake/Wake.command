#!/usr/bin/perl
# @file Wake.command
# @brief Send a single Wake-on-LAN request, directly or from your own Tailscale peer.
use strict;
use warnings;
use Socket qw(AF_INET SOCK_DGRAM SOL_SOCKET SO_BROADCAST inet_aton sockaddr_in);
use JSON::PP qw(decode_json);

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
        unless $text =~ /\A(?:[a-f0-9]{12}|[a-f0-9]{2}([:-])(?:[a-f0-9]{2}\1){4}[a-f0-9]{2})\z/i;
    $text =~ s/[:-]//g;
    die "Use a unicast Ethernet address.\n" if hex(substr($text, 0, 2)) & 1 or $text eq '000000000000';
    return lc $text;
}

## @brief Match an exact user-supplied peer in the local status. Never guess between similar names.
sub find_peer {
    my ($status, $name) = @_;
    die "Connect Tailscale on this Mac first.\n" unless ($status->{BackendState} // '') eq 'Running';
    $name =~ s/\.$//;
    die "Enter a Tailscale computer name.\n" unless length($name);
    my @peers = grep {
        my $dns = lc($_->{DNSName} // '');
        $dns =~ s/\.$//;
        my ($short) = split /\./, $dns;
        grep {defined $_ && lc($_) eq lc($name)} ($dns, $short, $_->{HostName}, @{$_->{TailscaleIPs} // []})
    } values %{$status->{Peer} // {}};
    die "Use one known computer's Tailscale IPv4 if names overlap.\n" unless @peers == 1;
    return $peers[0];
}

## @brief Require an unambiguous, canonical address in the tailnet IPv4 range.
sub tail_ip {
    my ($ip) = @_;
    return 0 unless $ip =~ /\A100\.([1-9][0-9]{1,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\z/;
    return $1 >= 64 && $1 < 128 && $2 <= 255 && $3 <= 255;
}

## @brief Require a personal Tailscale node with a known owner.
sub personal {
    my ($peer) = @_;
    return 0 unless ref($peer) eq 'HASH' && length($peer->{ID} // '') &&
        ($peer->{UserID} // '') =~ /\A[1-9][0-9]*\z/ && !$peer->{ShareeNode} && !$peer->{Expired};
    return !defined($peer->{Tags}) || (ref($peer->{Tags}) eq 'ARRAY' && !@{$peer->{Tags}});
}

## @brief Resolve only a separate, owned, untagged home computer's peer API.
sub find_sender {
    my ($status, $name, $target) = @_;
    my $peer = find_peer($status, $name);
    my $self = $status->{Self};
    die "Choose an untagged computer on your own Tailscale account.\n" unless personal($peer) &&
        personal($self) && $peer->{UserID} eq $self->{UserID} && $peer->{ID} ne $self->{ID};
    die "That computer appears offline. Choose an awake device on your home LAN.\n" unless $peer->{Online};
    my %ips = map {$_ => 1} @{$peer->{TailscaleIPs} // []};
    my @local = @{$self->{TailscaleIPs} // []};
    die "Choose a different computer as your wake sender.\n"
        if !@local || (defined($target) && $ips{$target}) || grep {$ips{$_}} @local;
    for my $url (@{$peer->{PeerAPIURL} // []}) {
        next unless $url =~ m{\Ahttp://([0-9.]{7,15}):([1-9][0-9]{0,4})/?\z};
        my ($ip, $port) = ($1, $2);
        return ($ip, $port) if $ips{$ip} && tail_ip($ip) && $port <= 65535;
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

## @brief Locate the installed command in one of the standard macOS locations.
sub tailscale {
    my ($cli) = grep { -x $_ } ('/Applications/Tailscale.app/Contents/MacOS/Tailscale',
        '/opt/homebrew/bin/tailscale', '/usr/local/bin/tailscale');
    die "Open Tailscale and install its command line tool first.\n" unless $cli;
    return $cli;
}

## @brief Read only local Tailscale status. Never echo the JSON, even if parsing fails.
sub status {
    my $cli = tailscale();
    local $SIG{ALRM} = sub { die "Tailscale did not answer in time.\n" };
    alarm 10;
    open(my $out, '-|', $cli, 'status', '--json') or die "Could not start Tailscale.\n";
    local $/;
    my $raw = <$out>;
    close($out) or die "Could not read Tailscale status. Connect this Mac first.\n";
    alarm 0;
    die "Unexpected size of Tailscale status.\n" if length($raw) > 4194304;
    my $data = eval { decode_json($raw) };
    die "Tailscale returned an unexpected status.\n" unless ref($data) eq 'HASH';
    return $data;
}

## @brief Parse bounded Sunshine discovery fields as routing hints. Never use them as device authorization.
sub suncat_reply {
    my ($xml) = @_;
    return 0 if !defined($xml) || length($xml) > 32768 || $xml =~ /<!|\x00/;
    return 0 unless $xml =~ /<root\b[^>]*\bstatus_code="200"[^>]*>/ && $xml =~ m{</root>\s*\z};
    for my $key (qw(hostname appversion uniqueid ExternalPort HttpsPort)) {
        my @fields = ($xml =~ m{<$key>([^<>]*)</$key>}g);
        return 0 unless @fields == 1 && $fields[0] =~ /\S/;
        return 0 if $key eq 'ExternalPort' && $fields[0] ne '48189';
        return 0 if $key eq 'HttpsPort' && $fields[0] ne '48184';
    }
    return 1;
}

## @brief Check the selected PC's own streaming endpoint without redirects or inherited proxy settings.
sub ready {
    my ($target) = @_;
    die "Check a Tailscale IPv4.\n" unless tail_ip($target);
    open(my $reply, '-|', '/usr/bin/curl', '-q', '--silent', '--fail', '--max-time', '3',
         '--max-filesize', '32768', '--noproxy', '*', '--proto', '=http', '--write-out', "\n%{http_code}",
         "http://$target:48189/serverinfo") or die "Cannot start curl.\n";
    local $/;
    my $xml = <$reply> // '';
    return close($reply) && $xml =~ s/\n200\z// && suncat_reply($xml);
}

## @brief An online flag can lag sleep, so require a fresh reply before skipping a requested wake.
sub answers {
    my ($target) = @_;
    die "Check a Tailscale IPv4.\n" unless tail_ip($target);
    my $cli = tailscale();
    open(my $reply, '-|', $cli, 'ping', '--until-direct=false', '--c', '1', '--timeout=2s', $target)
        or die "Could not start Tailscale.\n";
    local $/;
    my $text = <$reply> // '';
    return close($reply) && $text =~ /^pong from (?:.+ \(\Q$target\E\)|\Q$target\E) via /m;
}

## @brief Distinguish an answering streaming host from a PC with a stopped or blocked app.
sub check_pc {
    my ($target) = @_;
    return 1 if ready($target);
    return 0 unless answers($target);
    return 1 if ready($target);
    die "The PC answers Tailscale. Open Suncat on the PC and check access on 48189. No wake packet sent.\n";
}

## @brief Use Tailscale's own permission-checked peer endpoint over the encrypted tunnel.
sub remote_wake {
    my ($mac, $name, $target) = @_;
    my ($ip, $port) = find_sender(status(), $name, $target);
    my $address = join(':', $mac =~ /(..)/g);
    open(my $reply, '-|', '/usr/bin/curl', '-q', '--silent', '--max-time', '8', '--max-filesize', '16384',
         '--noproxy', '*', '--write-out', "\n%{http_code}", '--data-urlencode', "mac=$address",
         "http://$ip:$port/v0/wol") or die "Cannot start curl.\n";
    local $/;
    my $body = <$reply> // '';
    close($reply) or die "Tailscale peer request failed.\n";
    $body =~ s/\n(\d{3})$// or die "No response.\n";
    my $code = $1;
    die "Permission denied. Use your own untagged computer on the same Tailscale account.\n" if $code == 403;
    die "Wake service unavailable (HTTP $code). Check Tailscale on the home computer.\n" unless $code == 200;
    die "Unexpected wake reply size.\n" if length($body) > 16384;
    my $sent = eval { decode_json($body)->{SentTo} };
    die "No network interface sent the packet.\n" unless ref($sent) eq 'ARRAY' and grep {defined($_) && !ref($_) && /\S/} @$sent;
}

## @brief Collect the two local inputs. Never store them or install a listener.
sub main {
    print "\n  SUNCAT  /  Wake gaming PC\n\n";
    die "Use --status, --check or no option.\n" if @ARGV > 1 || (@ARGV && $ARGV[0] !~ /\A--(?:status|check)\z/);
    my $target;
    if (@ARGV) {
        my $pc = find_peer(status(), ask("Gaming PC Tailscale name: "));
        ($target) = grep {tail_ip($_)} @{$pc->{TailscaleIPs} // []};
        die "That PC needs a Tailscale IPv4 address.\n" unless defined $target;
        if (check_pc($target)) {
            print "Suncat is responding. Use the gaming PC's Tailscale address with :48189 in Moonlight.\n";
            return;
        }
        die "No reply. The PC may be asleep or unreachable. No wake packet sent.\n" if $ARGV[0] eq '--status';
    }
    my $mac = ethernet(ask("Gaming PC Ethernet MAC: "));
    my $sender = ask("Press Return for home Wi-Fi, or enter the OTHER home computer's Tailscale name: ");
    if (length($sender)) { remote_wake($mac, $sender, $target) } else { local_wake($mac) }
    print "Wake sent. Wait 30 seconds, then refresh Moonlight to confirm.\n";
}
main() unless caller;
1;
