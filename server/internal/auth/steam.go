package auth

import (
	"context"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"net/http"
	"net/url"
	"time"
)

// SteamIdentity is the identity string the client passes to
// ISteamUser::GetAuthTicketForWebApi. Steam only accepts the ticket when
// the server asks with the same string, so a ticket made for another
// service can't be replayed here.
const SteamIdentity = "porchlight"

const (
	steamPartnerAPI = "https://partner.steam-api.com"
	maxSteamTicket  = 4096 // hex characters; real tickets are a few hundred
)

// Steam checks Steam Web API auth tickets with Valve's partner Web API.
// It needs the game's app ID and a publisher Web API key from the
// Steamworks partner site (Users & Permissions > Manage Groups).
type Steam struct {
	AppID string
	Key   string

	// BaseURL is the Web API's address; empty means Valve's partner API.
	// Tests point it at a fake.
	BaseURL string
	// Client is the HTTP client to use; nil means one with a 10 s timeout.
	Client *http.Client
}

// SteamUser is a player Steam has vouched for.
type SteamUser struct {
	SteamID string // 64-bit Steam ID, in decimal
	Name    string // Steam display (persona) name; empty if Steam didn't say
}

// errSteamTicket means Steam looked at the ticket and refused it; other
// errors from Steam mean it couldn't be asked.
var errSteamTicket = errors.New("steam refused the ticket")

// Verify asks Steam whether ticketHex is a valid ticket for this app and
// identity, and if so who it belongs to. It then looks up their name; if
// that fails the user is still returned, with no name.
func (s *Steam) Verify(ctx context.Context, ticketHex string) (SteamUser, error) {
	if len(ticketHex) == 0 || len(ticketHex) > maxSteamTicket {
		return SteamUser{}, fmt.Errorf("%w: length %d", errSteamTicket, len(ticketHex))
	}
	if _, err := hex.DecodeString(ticketHex); err != nil {
		return SteamUser{}, fmt.Errorf("%w: not hex", errSteamTicket)
	}

	var auth struct {
		Response struct {
			Params *struct {
				Result          string `json:"result"`
				SteamID         string `json:"steamid"`
				OwnerSteamID    string `json:"ownersteamid"`
				VACBanned       bool   `json:"vacbanned"`
				PublisherBanned bool   `json:"publisherbanned"`
			} `json:"params"`
			Error *struct {
				Code int    `json:"errorcode"`
				Desc string `json:"errordesc"`
			} `json:"error"`
		} `json:"response"`
	}
	if err := s.get(ctx, "/ISteamUserAuth/AuthenticateUserTicket/v1/", url.Values{
		"appid":    {s.AppID},
		"ticket":   {ticketHex},
		"identity": {SteamIdentity},
	}, &auth); err != nil {
		return SteamUser{}, err
	}
	switch p := auth.Response.Params; {
	case auth.Response.Error != nil:
		return SteamUser{}, fmt.Errorf("%w: %d %s", errSteamTicket, auth.Response.Error.Code, auth.Response.Error.Desc)
	case p == nil:
		return SteamUser{}, errors.New("steam: AuthenticateUserTicket returned neither params nor error")
	case p.Result != "OK" || p.SteamID == "":
		return SteamUser{}, fmt.Errorf("%w: result %q", errSteamTicket, p.Result)
	case p.PublisherBanned:
		return SteamUser{}, fmt.Errorf("%w: publisher banned", errSteamTicket)
	}
	user := SteamUser{SteamID: auth.Response.Params.SteamID}

	var summaries struct {
		Response struct {
			Players []struct {
				SteamID     string `json:"steamid"`
				PersonaName string `json:"personaname"`
			} `json:"players"`
		} `json:"response"`
	}
	if err := s.get(ctx, "/ISteamUser/GetPlayerSummaries/v2/", url.Values{
		"steamids": {user.SteamID},
	}, &summaries); err != nil {
		return user, fmt.Errorf("steam: name lookup: %w", err)
	}
	for _, p := range summaries.Response.Players {
		if p.SteamID == user.SteamID {
			user.Name = p.PersonaName
		}
	}
	return user, nil
}

// get calls one Web API method and decodes its JSON. Errors never include
// the request URL, since it carries the publisher key.
func (s *Steam) get(ctx context.Context, path string, q url.Values, out any) error {
	base := s.BaseURL
	if base == "" {
		base = steamPartnerAPI
	}
	q.Set("key", s.Key)
	req, err := http.NewRequestWithContext(ctx, http.MethodGet, base+path+"?"+q.Encode(), nil)
	if err != nil {
		return fmt.Errorf("steam %s: bad request", path)
	}
	client := s.Client
	if client == nil {
		client = &http.Client{Timeout: 10 * time.Second}
	}
	resp, err := client.Do(req)
	if err != nil {
		var uerr *url.Error
		if errors.As(err, &uerr) {
			err = uerr.Err // drop the URL
		}
		return fmt.Errorf("steam %s: %w", path, err)
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		return fmt.Errorf("steam %s: HTTP %d", path, resp.StatusCode)
	}
	if err := json.NewDecoder(http.MaxBytesReader(nil, resp.Body, 1<<20)).Decode(out); err != nil {
		return fmt.Errorf("steam %s: decode: %w", path, err)
	}
	return nil
}
