// Package gateway connects WebSocket clients to a neighborhood. Each
// WebSocket message carries one binary Protobuf ClientMessage or ServerMessage.
package gateway

import (
	"context"
	"errors"
	"io"
	"log/slog"
	"net/http"
	"time"

	"github.com/coder/websocket"
	"google.golang.org/protobuf/proto"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

// Authenticator signs a player in from their Join message.
type Authenticator interface {
	SignIn(ctx context.Context, join *pb.Join) (sim.Player, error)
}

const (
	joinTimeout  = 10 * time.Second
	writeTimeout = 10 * time.Second
	maxMessage   = 64 << 10
)

// Handler serves the WebSocket endpoint for one neighborhood.
func Handler(n *sim.Neighborhood, auth Authenticator, log *slog.Logger) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		// The Unity client sends no Origin header, so the default same-origin
		// check passes it. Browsers are not a supported client yet.
		conn, err := websocket.Accept(w, r, nil)
		if err != nil {
			log.Warn("websocket accept failed", "err", err)
			return
		}
		conn.SetReadLimit(maxMessage)
		err = serve(r.Context(), conn, n, auth, log)
		var ce websocket.CloseError
		switch {
		// EOF is a client that went away without a close frame (the Unity client
		// aborts its socket on quit), which is a normal way to leave.
		case err == nil, errors.As(err, &ce), errors.Is(err, context.Canceled), errors.Is(err, io.EOF):
			conn.Close(websocket.StatusNormalClosure, "")
		default:
			log.Warn("connection ended", "remote", r.RemoteAddr, "err", err)
			conn.Close(websocket.StatusInternalError, "")
		}
	})
}

func serve(ctx context.Context, conn *websocket.Conn, n *sim.Neighborhood, auth Authenticator, log *slog.Logger) error {
	ctx, cancel := context.WithCancel(ctx)
	defer cancel()

	// The first message must be Join.
	joinCtx, joinCancel := context.WithTimeout(ctx, joinTimeout)
	first, err := read(joinCtx, conn)
	joinCancel()
	if err != nil {
		return err
	}
	join := first.GetJoin()
	if join == nil {
		return errors.New("first message was not Join")
	}

	player, err := auth.SignIn(ctx, join)
	if err != nil {
		log.Info("sign-in refused", "err", err)
		// Tell the client why, then end the connection normally.
		return writeOne(ctx, conn, &pb.ServerMessage{Msg: &pb.ServerMessage_Error{Error: &pb.Error{Message: err.Error()}}})
	}

	s := n.Join(ctx, player)
	if s == nil {
		return errors.New("neighborhood is not running")
	}
	defer n.Leave(s)

	// Writer: forward everything the neighborhood sends until it closes Out.
	writeErr := make(chan error, 1)
	go func() {
		writeErr <- writeLoop(ctx, conn, s.Out)
		cancel() // unblock the reader
	}()

	for {
		msg, err := read(ctx, conn)
		if err != nil {
			select {
			case werr := <-writeErr:
				if werr != nil {
					return werr
				}
			default:
			}
			return err
		}
		n.Submit(ctx, s, msg)
	}
}

func writeLoop(ctx context.Context, conn *websocket.Conn, out <-chan *pb.ServerMessage) error {
	for msg := range out {
		if err := writeOne(ctx, conn, msg); err != nil {
			return err
		}
	}
	return nil // neighborhood ended the session
}

func writeOne(ctx context.Context, conn *websocket.Conn, msg *pb.ServerMessage) error {
	data, err := proto.Marshal(msg)
	if err != nil {
		return err
	}
	wctx, cancel := context.WithTimeout(ctx, writeTimeout)
	defer cancel()
	return conn.Write(wctx, websocket.MessageBinary, data)
}

func read(ctx context.Context, conn *websocket.Conn) (*pb.ClientMessage, error) {
	typ, data, err := conn.Read(ctx)
	if err != nil {
		return nil, err
	}
	if typ != websocket.MessageBinary {
		return nil, errors.New("expected a binary message")
	}
	msg := &pb.ClientMessage{}
	if err := proto.Unmarshal(data, msg); err != nil {
		return nil, err
	}
	return msg, nil
}
