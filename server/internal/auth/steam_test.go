package auth

import (
	"context"
	"errors"
	"fmt"
	"io"
	"log/slog"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

const (
	goodTicket = "14000000aabbccdd"
	aliceID    = "76561197960287930"
)

// fakeSteam answers like Valve's partner Web API: goodTicket is Alice's,
// anything else is refused. names=false makes the name lookup fail.
func fakeSteam(t *testing.T, names bool) *httptest.Server {
	t.Helper()
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		q := r.URL.Query()
		if q.Get("key") != "secret" {
			w.WriteHeader(http.StatusForbidden)
			return
		}
		switch r.URL.Path {
		case "/ISteamUserAuth/AuthenticateUserTicket/v1/":
			if q.Get("appid") != "2960740" || q.Get("identity") != SteamIdentity || q.Get("ticket") != goodTicket {
				fmt.Fprint(w, `{"response":{"error":{"errorcode":101,"errordesc":"Invalid ticket"}}}`)
				return
			}
			fmt.Fprintf(w, `{"response":{"params":{"result":"OK","steamid":%q,"ownersteamid":%q,"vacbanned":false,"publisherbanned":false}}}`, aliceID, aliceID)
		case "/ISteamUser/GetPlayerSummaries/v2/":
			if !names {
				w.WriteHeader(http.StatusInternalServerError)
				return
			}
			fmt.Fprintf(w, `{"response":{"players":[{"steamid":%q,"personaname":"  Alice   from Steam "}]}}`, q.Get("steamids"))
		default:
			w.WriteHeader(http.StatusNotFound)
		}
	}))
	t.Cleanup(srv.Close)
	return srv
}

type fakeAccounts struct{ steamID, name string }

func (f *fakeAccounts) DevSignIn(_ context.Context, token, name string) (sim.Player, error) {
	return sim.Player{ID: "dev-" + token[:4], Name: name}, nil
}

func (f *fakeAccounts) SteamSignIn(_ context.Context, steamID, name string) (sim.Player, error) {
	f.steamID, f.name = steamID, name
	return sim.Player{ID: "steam-" + steamID, Name: name}, nil
}

func service(srv *httptest.Server, accounts Accounts) Service {
	return Service{
		Accounts: accounts,
		Steam:    &Steam{AppID: "2960740", Key: "secret", BaseURL: srv.URL, Client: srv.Client()},
		Log:      slog.New(slog.NewTextHandler(io.Discard, nil)),
	}
}

func steamJoin(ticket, name string) *pb.Join {
	return &pb.Join{PlayerName: name, Credential: &pb.Join_SteamTicket{SteamTicket: ticket}}
}

func TestSteamSignInUsesSteamName(t *testing.T) {
	accounts := &fakeAccounts{}
	p, err := service(fakeSteam(t, true), accounts).SignIn(context.Background(), steamJoin(goodTicket, "Impostor"))
	if err != nil {
		t.Fatal(err)
	}
	if accounts.steamID != aliceID || p.Name != "Alice from Steam" {
		t.Fatalf("got %v (steam id %q), want Alice from Steam", p, accounts.steamID)
	}
}

func TestSteamSignInFallsBackToClientName(t *testing.T) {
	accounts := &fakeAccounts{}
	p, err := service(fakeSteam(t, false), accounts).SignIn(context.Background(), steamJoin(goodTicket, "Alice"))
	if err != nil || p.Name != "Alice" || accounts.steamID != aliceID {
		t.Fatalf("got %v, %v", p, err)
	}
}

func TestSteamSignInRefusesBadTickets(t *testing.T) {
	s := service(fakeSteam(t, true), &fakeAccounts{})
	for _, ticket := range []string{"", "nothex!", "deadbeef", strings.Repeat("ab", maxSteamTicket)} {
		if _, err := s.SignIn(context.Background(), steamJoin(ticket, "x")); !errors.Is(err, ErrSteamRefused) {
			t.Errorf("ticket %.12q: got %v, want ErrSteamRefused", ticket, err)
		}
	}
}

func TestSteamDownIsNotARefusal(t *testing.T) {
	srv := fakeSteam(t, true)
	s := service(srv, &fakeAccounts{})
	s.Steam.Key = "wrong" // the fake answers 403
	_, err := s.SignIn(context.Background(), steamJoin(goodTicket, "x"))
	if !errors.Is(err, ErrSteamDown) {
		t.Fatalf("got %v, want ErrSteamDown", err)
	}
	if strings.Contains(err.Error(), "wrong") {
		t.Fatal("the error shown to the player must not include the key")
	}
}

func TestSignInModes(t *testing.T) {
	ctx := context.Background()
	devJoin := &pb.Join{PlayerName: "Dev", Credential: &pb.Join_DevToken{DevToken: strings.Repeat("a", 32)}}

	off := Service{Accounts: &fakeAccounts{}}
	if _, err := off.SignIn(ctx, devJoin); !errors.Is(err, ErrDevOff) {
		t.Errorf("dev sign-in when off: got %v", err)
	}
	if _, err := off.SignIn(ctx, steamJoin(goodTicket, "x")); !errors.Is(err, ErrSteamOff) {
		t.Errorf("steam sign-in with no key: got %v", err)
	}
	if _, err := off.SignIn(ctx, &pb.Join{}); !errors.Is(err, ErrNoCredential) {
		t.Errorf("no credential: got %v", err)
	}
	on := Service{Accounts: &fakeAccounts{}, AllowDev: true}
	if p, err := on.SignIn(ctx, devJoin); err != nil || p.Name != "Dev" {
		t.Errorf("dev sign-in when on: %v, %v", p, err)
	}
}
